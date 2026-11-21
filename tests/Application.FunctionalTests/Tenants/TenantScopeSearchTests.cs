using System.Net;
using System.Text.Json;
using BHMS_Backend.Application.FunctionalTests.Properties;
using BHMS_Backend.Domain.Constants;
using static BHMS_Backend.Application.FunctionalTests.Tenants.TenantTestSupport;

namespace BHMS_Backend.Application.FunctionalTests.Tenants;

/// <summary>Owner scope search, DEC-083.</summary>
public sealed class TenantScopeSearchTests : TestBase
{
    [Test]
    public async Task OwnerShouldFindATenantAtAnyPropertyAndNothingElseIsExposed()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var first = await HierarchyTestSupport.AddPropertyAsync("TSC-A");
        var second = await HierarchyTestSupport.AddPropertyAsync("TSC-B");
        var managerA = await StaffAsync(owner, "tsc-a@local", first, Roles.Manager);
        var managerB = await StaffAsync(owner, "tsc-b@local", second, Roles.Manager);
        await CreateIdAsync(
            managerA,
            first.Id,
            new { fullName = "Nguyễn Văn An", phone = "0901 234 567" }
        );
        await CreateIdAsync(
            managerB,
            second.Id,
            new
            {
                fullName = "Trần Thị Đào",
                identityDocument = new { type = "CCCD", number = "0790AB" },
            }
        );
        var ownerToken = await HierarchyTestSupport.TokenAsync(owner);

        using var byName = await ScopeSearchAsync(ownerToken, new { fullName = "dao" });
        var text = await byName.Content.ReadAsStringAsync();
        byName.StatusCode.ShouldBe(HttpStatusCode.OK, text);
        byName.Headers.CacheControl!.NoStore.ShouldBeTrue();
        using var page = JsonDocument.Parse(text);
        Names(page).ShouldBe(["Trần Thị Đào"]);
        page.RootElement.GetProperty("items")[0]
            .EnumerateObject()
            .Select(member => member.Name)
            .Order()
            .ShouldBe(["fullName", "id", "phone", "status", "version"]);

        using var byPhone = await ScopeSearchAsync(ownerToken, new { phone = "0901" });
        Names(JsonDocument.Parse(await byPhone.Content.ReadAsStringAsync()))
            .ShouldBe(["Nguyễn Văn An"]);
        using var byDocument = await ScopeSearchAsync(
            ownerToken,
            new { documentNumber = "0790ab" }
        );
        Names(JsonDocument.Parse(await byDocument.Content.ReadAsStringAsync()))
            .ShouldBe(["Trần Thị Đào"]);
    }

    [Test]
    public async Task StaffShouldBeForbiddenAndAMissingCriterionShouldBeRejected()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("TSC-S");
        var manager = await StaffAsync(owner, "tsc-s@local", property, Roles.Manager);
        var ownerToken = await HierarchyTestSupport.TokenAsync(owner);

        using var staff = await ScopeSearchAsync(manager, new { fullName = "An" });
        await ProblemAsync(staff, HttpStatusCode.Forbidden, "forbidden");

        using var none = await ScopeSearchAsync(ownerToken, new { fullName = "   " });
        await ProblemAsync(none, HttpStatusCode.BadRequest, "validation_failed");
    }

    [Test]
    public async Task ScopeSearchShouldNotBeRateLimited()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var ownerToken = await HierarchyTestSupport.TokenAsync(owner);

        for (var index = 0; index < 15; index++)
        {
            using var allowed = await ScopeSearchAsync(
                ownerToken,
                new { documentNumber = $"D{index}" }
            );
            allowed.StatusCode.ShouldBe(HttpStatusCode.OK);
        }
    }

    [Test]
    public async Task OwnerShouldListTheTenantsNotYetLinkedToAProperty()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var first = await HierarchyTestSupport.AddPropertyAsync("TSC-L1");
        var second = await HierarchyTestSupport.AddPropertyAsync("TSC-L2");
        var managerA = await StaffAsync(owner, "tsc-l1@local", first, Roles.Manager);
        var ownerToken = await HierarchyTestSupport.TokenAsync(owner);
        var tenant = await CreateIdAsync(managerA, first.Id, new { fullName = "Lê Văn Cường" });

        // No criterion is needed, and a Tenant linked only at the first Property is listed for the second.
        using var forSecond = await ScopeSearchAsync(
            ownerToken,
            new { notLinkedToPropertyId = second.Id }
        );
        Names(JsonDocument.Parse(await forSecond.Content.ReadAsStringAsync()))
            .ShouldContain("Lê Văn Cường");
        using var forFirst = await ScopeSearchAsync(
            ownerToken,
            new { notLinkedToPropertyId = first.Id }
        );
        Names(JsonDocument.Parse(await forFirst.Content.ReadAsStringAsync()))
            .ShouldNotContain("Lê Văn Cường");

        // Once linked at the second Property, it drops out of that list.
        using var detail = await GetJsonAsync(ownerToken, first.Id, tenant);
        using var linked = await HierarchyTestSupport.SendAsync(
            ownerToken,
            HttpMethod.Post,
            $"{Route(second.Id)}/{tenant:D}/link",
            new { version = detail.RootElement.GetProperty("version").GetUInt32() }
        );
        linked.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var afterLink = await ScopeSearchAsync(
            ownerToken,
            new { notLinkedToPropertyId = second.Id }
        );
        Names(JsonDocument.Parse(await afterLink.Content.ReadAsStringAsync()))
            .ShouldNotContain("Lê Văn Cường");
    }
}
