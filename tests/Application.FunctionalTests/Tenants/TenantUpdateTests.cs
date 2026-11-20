using System.Net;
using System.Text.Json;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.FunctionalTests.Properties;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static BHMS_Backend.Application.FunctionalTests.Tenants.TenantTestSupport;

namespace BHMS_Backend.Application.FunctionalTests.Tenants;

/// <summary>Profile update: AC-MG02-002 and 011, DEC-083 and DEC-084.</summary>
public sealed class TenantUpdateTests : TestBase
{
    private static object Profile(
        string fullName = "Nguyễn Văn An",
        string? phone = "0901 234 567",
        string? documentNumber = "079099000123",
        string? address = "Hà Nội",
        uint version = 1,
        string reason = "Cập nhật hồ sơ"
    ) =>
        new
        {
            fullName,
            phone,
            email = (string?)null,
            gender = (string?)null,
            dateOfBirth = (string?)null,
            permanentAddress = address,
            occupation = (string?)null,
            workplaceOrSchool = (string?)null,
            note = (string?)null,
            emergencyContact = (object?)null,
            identityDocument = documentNumber is null
                ? null
                : new
                {
                    type = "CCCD",
                    number = documentNumber,
                    issueDate = (string?)null,
                    issuePlace = (string?)null,
                },
            version,
            reason,
        };

    private static object NewTenant(string number) =>
        new
        {
            fullName = "Nguyễn Văn An",
            phone = "0901 234 567",
            permanentAddress = "Hà Nội",
            identityDocument = new { type = "CCCD", number },
        };

    private static async Task<uint> VersionAsync(string token, Guid propertyId, Guid id)
    {
        using var detail = await GetJsonAsync(token, propertyId, id);
        return detail.RootElement.GetProperty("version").GetUInt32();
    }

    [Test]
    public async Task UpdateShouldReplaceFieldsBumpVersionAndAuditNamesAndReason()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("TEN-UPD");
        var manager = await StaffAsync(owner, "ten-upd@local", property, Roles.Manager);
        var id = await CreateIdAsync(manager, property.Id, NewTenant("079099000123"));
        var version = await VersionAsync(manager, property.Id, id);

        using var response = await UpdateAsync(
            manager,
            property.Id,
            id,
            Profile(fullName: "Nguyễn Văn Bình", version: version, reason: " Sửa tên ")
        );

        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
        using var body = JsonDocument.Parse(text);
        body.RootElement.EnumerateObject()
            .Select(member => member.Name)
            .ShouldBe(["id", "propertyId", "version"]);
        body.RootElement.GetProperty("version").GetUInt32().ShouldNotBe(version);
        using var detail = await GetJsonAsync(manager, property.Id, id);
        detail.RootElement.GetProperty("fullName").GetString().ShouldBe("Nguyễn Văn Bình");

        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var audit = await db.AuditEvents.SingleAsync(item =>
            item.Action == AuditAction.UpdateTenant
        );
        audit.Outcome.ShouldBe(AuditOutcome.Succeeded);
        audit.BusinessReason.ShouldBe("Sửa tên");
        audit.ChangesJson.ShouldContain("FullName");
        audit.ChangesJson.ShouldNotContain("Bình");
        audit.ChangesJson.ShouldNotContain("PreviousDocumentNumber");
    }

    [Test]
    public async Task UpdateWithoutChangesShouldKeepTheVersionAndWriteNoAudit()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("TEN-NOP");
        var manager = await StaffAsync(owner, "ten-nop@local", property, Roles.Manager);
        var id = await CreateIdAsync(manager, property.Id, NewTenant("079099000123"));
        var version = await VersionAsync(manager, property.Id, id);

        using var response = await UpdateAsync(manager, property.Id, id, Profile(version: version));

        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
        JsonDocument.Parse(text).RootElement.GetProperty("version").GetUInt32().ShouldBe(version);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await db.AuditEvents.CountAsync(item => item.Action == AuditAction.UpdateTenant)).ShouldBe(
            0
        );
    }

    [Test]
    public async Task ReplacingTheDocumentShouldFreeTheOldNumberAndAuditIt()
    {
        // AC-MG02-002
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("TEN-REL");
        var manager = await StaffAsync(owner, "ten-rel@local", property, Roles.Manager);
        var id = await CreateIdAsync(manager, property.Id, NewTenant("079099000123"));
        var version = await VersionAsync(manager, property.Id, id);

        using var replaced = await UpdateAsync(
            manager,
            property.Id,
            id,
            Profile(documentNumber: "079099000999", version: version)
        );
        replaced.StatusCode.ShouldBe(HttpStatusCode.OK, await replaced.Content.ReadAsStringAsync());

        // The freed number is available to another Tenant at once.
        await CreateIdAsync(manager, property.Id, NewTenant("079099000123"));
        using var duplicate = await CreateAsync(manager, property.Id, NewTenant("079099000999"));
        await ProblemAsync(duplicate, HttpStatusCode.Conflict, "duplicate_resource");

        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var audit = await db.AuditEvents.SingleAsync(item =>
            item.Action == AuditAction.UpdateTenant
        );
        audit.ChangesJson.ShouldContain("PreviousDocumentNumber");
        audit.ChangesJson.ShouldContain("079099000123");
        audit.ChangesJson.ShouldNotContain("079099000999");
    }

    [Test]
    public async Task UpdateToAnExistingNumberShouldBeRejectedAndLeaveTheTenantUnchanged()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("TEN-DUP");
        var manager = await StaffAsync(owner, "ten-dupu@local", property, Roles.Manager);
        await CreateIdAsync(manager, property.Id, NewTenant("111"));
        var id = await CreateIdAsync(manager, property.Id, NewTenant("222"));
        var version = await VersionAsync(manager, property.Id, id);

        using var response = await UpdateAsync(
            manager,
            property.Id,
            id,
            Profile(documentNumber: " 111 ", version: version)
        );

        await ProblemAsync(response, HttpStatusCode.Conflict, "duplicate_resource");
        using var detail = await GetJsonAsync(manager, property.Id, id);
        detail
            .RootElement.GetProperty("identityDocument")
            .GetProperty("number")
            .GetString()
            .ShouldBe("222");
    }

    [Test]
    public async Task StaleVersionShouldReturnConflictAndChangeNothing()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("TEN-STA");
        var manager = await StaffAsync(owner, "ten-sta@local", property, Roles.Manager);
        var id = await CreateIdAsync(manager, property.Id, NewTenant("079099000123"));
        var version = await VersionAsync(manager, property.Id, id);
        using var first = await UpdateAsync(
            manager,
            property.Id,
            id,
            Profile(fullName: "Một", version: version)
        );
        first.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var stale = await UpdateAsync(
            manager,
            property.Id,
            id,
            Profile(fullName: "Hai", version: version)
        );

        await ProblemAsync(stale, HttpStatusCode.Conflict, "concurrency_conflict");
        using var detail = await GetJsonAsync(manager, property.Id, id);
        detail.RootElement.GetProperty("fullName").GetString().ShouldBe("Một");
    }

    [Test]
    public async Task CallerWithoutSensitiveReadShouldKeepStoredValuesAndBeRejectedForNewOnes()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("TEN-CLK");
        var manager = await StaffAsync(owner, "ten-clk-m@local", property, Roles.Manager);
        var clerk = await StaffAsync(
            owner,
            "ten-clk-c@local",
            property,
            Roles.CashierAccountant,
            Capabilities.TenantManage
        );
        var id = await CreateIdAsync(manager, property.Id, NewTenant("079099000123"));
        var version = await VersionAsync(clerk, property.Id, id);

        using var kept = await UpdateAsync(
            clerk,
            property.Id,
            id,
            Profile(fullName: "Tên mới", documentNumber: null, address: null, version: version)
        );
        kept.StatusCode.ShouldBe(HttpStatusCode.OK, await kept.Content.ReadAsStringAsync());
        var next = await VersionAsync(clerk, property.Id, id);
        using var rejected = await UpdateAsync(
            clerk,
            property.Id,
            id,
            Profile(documentNumber: "X1", version: next)
        );
        await ProblemAsync(rejected, HttpStatusCode.Forbidden, "forbidden");

        using var detail = await GetJsonAsync(manager, property.Id, id);
        detail.RootElement.GetProperty("fullName").GetString().ShouldBe("Tên mới");
        detail.RootElement.GetProperty("permanentAddress").GetString().ShouldBe("Hà Nội");
        detail
            .RootElement.GetProperty("identityDocument")
            .GetProperty("number")
            .GetString()
            .ShouldBe("079099000123");
    }

    [Test]
    public async Task ClearingOptionalValuesAndAMissingReasonShouldBehaveAsSpecified()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("TEN-CLR");
        var manager = await StaffAsync(owner, "ten-clr@local", property, Roles.Manager);
        var id = await CreateIdAsync(manager, property.Id, NewTenant("079099000123"));
        var version = await VersionAsync(manager, property.Id, id);

        using var noReason = await UpdateAsync(
            manager,
            property.Id,
            id,
            Profile(version: version, reason: "   ")
        );
        await ProblemAsync(noReason, HttpStatusCode.BadRequest, "validation_failed");

        using var cleared = await UpdateAsync(
            manager,
            property.Id,
            id,
            Profile(documentNumber: null, address: null, phone: null, version: version)
        );
        cleared.StatusCode.ShouldBe(HttpStatusCode.OK, await cleared.Content.ReadAsStringAsync());
        using var detail = await GetJsonAsync(manager, property.Id, id);
        detail.RootElement.GetProperty("identityDocument").ValueKind.ShouldBe(JsonValueKind.Null);
        detail.RootElement.GetProperty("phone").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Test]
    public async Task TenantAtAnotherPropertyShouldReturnNotFound()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var first = await HierarchyTestSupport.AddPropertyAsync("TEN-A");
        var second = await HierarchyTestSupport.AddPropertyAsync("TEN-B");
        var managerA = await StaffAsync(owner, "ten-ua@local", first, Roles.Manager);
        var managerB = await StaffAsync(owner, "ten-ub@local", second, Roles.Manager);
        var id = await CreateIdAsync(managerA, first.Id, NewTenant("079099000123"));

        using var response = await UpdateAsync(managerB, second.Id, id, Profile());

        await ProblemAsync(response, HttpStatusCode.NotFound, "resource_not_found");
    }
}
