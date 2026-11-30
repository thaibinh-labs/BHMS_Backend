using System.Net;
using System.Text.Json;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.FunctionalTests.Properties;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static BHMS_Backend.Application.FunctionalTests.Tenants.TenantTestSupport;

namespace BHMS_Backend.Application.FunctionalTests.Tenants;

public sealed class TenantLinkingTests : TestBase
{
    private static Task<HttpResponseMessage> LinkAsync(
        string token,
        Guid propertyId,
        Guid tenantId,
        uint version
    ) =>
        HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            $"{Route(propertyId)}/{tenantId:D}/link",
            new { version }
        );

    private static Task<HttpResponseMessage> EndLinkAsync(
        string token,
        Guid propertyId,
        Guid tenantId,
        uint version,
        string? reason = null
    ) =>
        HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            $"{Route(propertyId)}/{tenantId:D}/end-link",
            new { version, reason }
        );

    private static async Task<uint> VersionAsync(string token, Guid propertyId, Guid id)
    {
        using var detail = await GetJsonAsync(token, propertyId, id);
        return detail.RootElement.GetProperty("version").GetUInt32();
    }

    private static async Task<uint> ReadVersionAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
        using var body = JsonDocument.Parse(text);
        body.RootElement.EnumerateObject()
            .Select(member => member.Name)
            .ShouldBe(["id", "propertyId", "version"]);

        return body.RootElement.GetProperty("version").GetUInt32();
    }

    [Test]
    public async Task OwnerShouldLinkATenantToAnotherPropertyAndStaffThereCanReadIt()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var first = await HierarchyTestSupport.AddPropertyAsync("LNK-A");
        var second = await HierarchyTestSupport.AddPropertyAsync("LNK-B");
        var managerA = await StaffAsync(owner, "lnk-a@local", first, Roles.Manager);
        var managerB = await StaffAsync(owner, "lnk-b@local", second, Roles.Manager);
        var ownerToken = await HierarchyTestSupport.TokenAsync(owner);
        var id = await CreateIdAsync(managerA, first.Id, new { fullName = "Nguyễn Văn An" });
        var version = await VersionAsync(managerA, first.Id, id);
        using var hidden = await GetAsync(managerB, second.Id, id);
        await ProblemAsync(hidden, HttpStatusCode.NotFound, "resource_not_found");

        using var linked = await LinkAsync(ownerToken, second.Id, id, version);

        (await ReadVersionAsync(linked)).ShouldNotBe(version);
        using var visible = await GetJsonAsync(managerB, second.Id, id);
        visible.RootElement.GetProperty("fullName").GetString().ShouldBe("Nguyễn Văn An");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await db.TenantPropertyLinks.CountAsync(link => link.TenantId == id)).ShouldBe(2);
        var audit = await db.AuditEvents.SingleAsync(item => item.Action == AuditAction.LinkTenant);
        audit.Outcome.ShouldBe(AuditOutcome.Succeeded);
        audit.ResourceId.ShouldBe(id);
        audit.PropertyId.ShouldBe(second.Id);
    }

    [Test]
    public async Task OnlyTheOwnerMayLinkAndTheRulesShouldHold()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var first = await HierarchyTestSupport.AddPropertyAsync("LNK-R1");
        var second = await HierarchyTestSupport.AddPropertyAsync("LNK-R2");
        var managerA = await StaffAsync(owner, "lnk-r1@local", first, Roles.Manager);
        var managerB = await StaffAsync(owner, "lnk-r2@local", second, Roles.Manager);
        var ownerToken = await HierarchyTestSupport.TokenAsync(owner);
        var id = await CreateIdAsync(managerA, first.Id, new { fullName = "Trần Thị Đào" });
        var version = await VersionAsync(managerA, first.Id, id);

        using var staff = await LinkAsync(managerB, second.Id, id, version);
        await ProblemAsync(staff, HttpStatusCode.Forbidden, "forbidden");
        using var missing = await LinkAsync(ownerToken, second.Id, Guid.NewGuid(), version);
        await ProblemAsync(missing, HttpStatusCode.NotFound, "resource_not_found");
        using var stale = await LinkAsync(ownerToken, second.Id, id, version + 5);
        await ProblemAsync(stale, HttpStatusCode.Conflict, "concurrency_conflict");
        using var already = await LinkAsync(ownerToken, first.Id, id, version);
        await ProblemAsync(already, HttpStatusCode.Conflict, "lifecycle_conflict");
    }

    [Test]
    public async Task EndingALinkShouldHideTheTenantThereKeepItElsewhereAndAllowLinkingAgain()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var first = await HierarchyTestSupport.AddPropertyAsync("LNK-E1");
        var second = await HierarchyTestSupport.AddPropertyAsync("LNK-E2");
        var managerA = await StaffAsync(owner, "lnk-e1@local", first, Roles.Manager);
        var managerB = await StaffAsync(owner, "lnk-e2@local", second, Roles.Manager);
        var ownerToken = await HierarchyTestSupport.TokenAsync(owner);
        var id = await CreateIdAsync(managerA, first.Id, new { fullName = "Lê Hoàng Phúc" });
        using var linked = await LinkAsync(
            ownerToken,
            second.Id,
            id,
            await VersionAsync(managerA, first.Id, id)
        );
        var version = await ReadVersionAsync(linked);

        using var ended = await EndLinkAsync(managerB, second.Id, id, version, "  Chuyển đi  ");

        var next = await ReadVersionAsync(ended);
        using var hidden = await GetAsync(managerB, second.Id, id);
        await ProblemAsync(hidden, HttpStatusCode.NotFound, "resource_not_found");
        (await VersionAsync(managerA, first.Id, id)).ShouldBe(next);
        using var again = await LinkAsync(ownerToken, second.Id, id, next);
        await ReadVersionAsync(again);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await db.TenantPropertyLinks.CountAsync(link => link.TenantId == id)).ShouldBe(3);
        var audit = await db.AuditEvents.SingleAsync(item =>
            item.Action == AuditAction.EndTenantLink
        );
        audit.PropertyId.ShouldBe(second.Id);
        audit.BusinessReason.ShouldBe("Chuyển đi");
    }

    [Test]
    public async Task TheLastActiveLinkAndAStaleVersionShouldNotBeEnded()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("LNK-L");
        var other = await HierarchyTestSupport.AddPropertyAsync("LNK-O");
        var manager = await StaffAsync(owner, "lnk-l@local", property, Roles.Manager);
        var outsider = await StaffAsync(owner, "lnk-o@local", other, Roles.Manager);
        var id = await CreateIdAsync(manager, property.Id, new { fullName = "Phạm Mới" });
        var version = await VersionAsync(manager, property.Id, id);

        using var last = await EndLinkAsync(manager, property.Id, id, version);
        await ProblemAsync(last, HttpStatusCode.Conflict, "lifecycle_conflict");
        using var stale = await EndLinkAsync(manager, property.Id, id, version + 5);
        await ProblemAsync(stale, HttpStatusCode.Conflict, "concurrency_conflict");
        using var unlinked = await EndLinkAsync(outsider, other.Id, id, version);
        await ProblemAsync(unlinked, HttpStatusCode.NotFound, "resource_not_found");
        (await VersionAsync(manager, property.Id, id)).ShouldBe(version);
    }

    private static object Profile(string fullName, uint version) =>
        new
        {
            fullName,
            phone = (string?)null,
            email = (string?)null,
            gender = (string?)null,
            dateOfBirth = (string?)null,
            permanentAddress = (string?)null,
            occupation = (string?)null,
            workplaceOrSchool = (string?)null,
            note = (string?)null,
            emergencyContact = (object?)null,
            identityDocument = (object?)null,
            version,
            reason = "Cập nhật hồ sơ",
        };

    private static async Task<bool> SharedAsync(string token, Guid propertyId, Guid id)
    {
        using var detail = await GetJsonAsync(token, propertyId, id);
        return detail.RootElement.GetProperty("shared").GetBoolean();
    }

    [Test]
    public async Task SharedShouldBeSetByAnySecondLinkAndNeverCleared()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var first = await HierarchyTestSupport.AddPropertyAsync("LNK-S1");
        var second = await HierarchyTestSupport.AddPropertyAsync("LNK-S2");
        var managerA = await StaffAsync(owner, "lnk-s1@local", first, Roles.Manager);
        var managerB = await StaffAsync(owner, "lnk-s2@local", second, Roles.Manager);
        var ownerToken = await HierarchyTestSupport.TokenAsync(owner);
        var id = await CreateIdAsync(managerA, first.Id, new { fullName = "Vũ Minh" });
        (await SharedAsync(managerA, first.Id, id)).ShouldBeFalse();

        using var linked = await LinkAsync(
            ownerToken,
            second.Id,
            id,
            await VersionAsync(managerA, first.Id, id)
        );
        await ReadVersionAsync(linked);
        (await SharedAsync(managerA, first.Id, id)).ShouldBeTrue();
        (await SharedAsync(managerB, second.Id, id)).ShouldBeTrue();

        using var ended = await EndLinkAsync(
            managerB,
            second.Id,
            id,
            await VersionAsync(managerA, first.Id, id)
        );
        await ReadVersionAsync(ended);
        (await SharedAsync(managerA, first.Id, id)).ShouldBeTrue();
    }

    [Test]
    public async Task OnlyTheOwnerMayUpdateASharedTenant()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var first = await HierarchyTestSupport.AddPropertyAsync("LNK-U1");
        var second = await HierarchyTestSupport.AddPropertyAsync("LNK-U2");
        var managerA = await StaffAsync(owner, "lnk-u1@local", first, Roles.Manager);
        var ownerToken = await HierarchyTestSupport.TokenAsync(owner);
        var id = await CreateIdAsync(managerA, first.Id, new { fullName = "Đỗ Quang" });
        var version = await VersionAsync(managerA, first.Id, id);
        using var unshared = await UpdateAsync(
            managerA,
            first.Id,
            id,
            Profile("Đỗ Quang A", version)
        );
        version = await ReadVersionAsync(unshared);
        using var linked = await LinkAsync(ownerToken, second.Id, id, version);
        version = await ReadVersionAsync(linked);

        using var staff = await UpdateAsync(managerA, first.Id, id, Profile("Đỗ Quang B", version));
        await ProblemAsync(staff, HttpStatusCode.Forbidden, "forbidden");
        using var byOwner = await UpdateAsync(
            ownerToken,
            first.Id,
            id,
            Profile("Đỗ Quang B", version)
        );
        await ReadVersionAsync(byOwner);

        using var detail = await GetJsonAsync(managerA, first.Id, id);
        detail.RootElement.GetProperty("fullName").GetString().ShouldBe("Đỗ Quang B");
    }

    [Test]
    public async Task OnlyTheOwnerMayChangeTheStatusOfASharedTenant()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var first = await HierarchyTestSupport.AddPropertyAsync("LNK-T1");
        var second = await HierarchyTestSupport.AddPropertyAsync("LNK-T2");
        var managerA = await StaffAsync(owner, "lnk-t1@local", first, Roles.Manager);
        var ownerToken = await HierarchyTestSupport.TokenAsync(owner);
        var id = await CreateIdAsync(managerA, first.Id, new { fullName = "Phan Thu" });
        using var linked = await LinkAsync(
            ownerToken,
            second.Id,
            id,
            await VersionAsync(managerA, first.Id, id)
        );
        var version = await ReadVersionAsync(linked);
        var status = new
        {
            isActive = false,
            reason = "Chuyển đi",
            version,
        };

        using var staff = await HierarchyTestSupport.SendAsync(
            managerA,
            HttpMethod.Put,
            $"{TenantTestSupport.Route(first.Id)}/{id:D}/status",
            status
        );
        await ProblemAsync(staff, HttpStatusCode.Forbidden, "forbidden");
        using var byOwner = await HierarchyTestSupport.SendAsync(
            ownerToken,
            HttpMethod.Put,
            $"{TenantTestSupport.Route(first.Id)}/{id:D}/status",
            status
        );
        (await ReadVersionAsync(byOwner)).ShouldNotBe(version);
    }
}
