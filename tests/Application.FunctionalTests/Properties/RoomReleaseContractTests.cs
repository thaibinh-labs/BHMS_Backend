using System.Net;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Web.Contracts;

namespace BHMS_Backend.Application.FunctionalTests.Properties;

public sealed class RoomReleaseContractTests : TestBase
{
    [Test]
    public async Task RoomAuditsShouldFilterByAuthoritativePropertyResourceAndActionAndMaskCommercialChanges()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var token = await HierarchyTestSupport.TokenAsync(owner);
        var a = await HierarchyTestSupport.AddPropertyAsync("ROOM-AUDIT-A");
        var b = await HierarchyTestSupport.AddPropertyAsync("ROOM-AUDIT-B");
        var first = await RoomMutationTests.AddRoomAsync(a.Id);
        var second = await RoomMutationTests.AddRoomAsync(b.Id);
        foreach (var room in new[] { first, second })
        {
            using var update = await HierarchyTestSupport.SendAsync(
                token,
                HttpMethod.Put,
                $"/api/v1/properties/{room.PropertyId}/rooms/{room.Id}",
                new UpdateRoomRequest("Changed", 987654, 3, room.Version)
            );
            update.StatusCode.ShouldBe(HttpStatusCode.OK);
        }
        var cashier = await TestApp.RunAsUserAsync(
            "room-audit-reader@local",
            "Testing1234!",
            [Roles.CashierAccountant]
        );
        await HierarchyTestSupport.AssignAsync(
            owner,
            cashier,
            a,
            Roles.CashierAccountant,
            [Capabilities.AuditRead]
        );
        var reader = await HierarchyTestSupport.TokenAsync(cashier);
        using var list = await HierarchyTestSupport.SendAsync(
            reader,
            HttpMethod.Get,
            $"/api/v1/audit-events?propertyId={a.Id}&resourceType=Room&resourceId={first.Id}&action=room.update"
        );
        var page = await HierarchyTestSupport.ReadAsync<AuditPageResponse<AuditSummaryResponse>>(
            list
        );
        var audit = page.Items.Single();
        audit.Property?.Id.ShouldBe(a.Id);
        audit.Resource.Id.ShouldBe(first.Id);
        audit.Action.ShouldBe(AuditAction.UpdateRoom);
        audit.Property!.Current!.Code.ShouldBe(a.Code.Value);
        audit.Property.Current.Name.ShouldBe(a.Name);
        audit.Resource.Current!.Code.ShouldBe(first.Code);
        audit.Resource.Current.Name.ShouldBeNull();
        audit.Resource.Reference.ShouldBeNull();
        using var detail = await HierarchyTestSupport.SendAsync(
            reader,
            HttpMethod.Get,
            $"/api/v1/audit-events/{audit.Id}"
        );
        var changes = await HierarchyTestSupport.ReadAsync<AuditDetailResponse>(detail);
        changes.Event.ShouldBeEquivalentTo(audit);
        var price = changes.Changes.Single(change => change.Name == "CurrentRentalAmount");
        price.IsRedacted.ShouldBeTrue();
        price.Before.ShouldBeNull();
        price.After.ShouldBeNull();
        changes.Changes.Single(change => change.Name == "TypeLabel").IsRedacted.ShouldBeFalse();
        using var hidden = await HierarchyTestSupport.SendAsync(
            reader,
            HttpMethod.Get,
            $"/api/v1/audit-events?propertyId={b.Id}&resourceType=Room&resourceId={second.Id}"
        );
        await BuildingHierarchyTests.AssertProblemAsync(
            hidden,
            HttpStatusCode.NotFound,
            "resource_not_found"
        );
        using var ownerDetail = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Get,
            $"/api/v1/audit-events/{audit.Id}"
        );
        (await HierarchyTestSupport.ReadAsync<AuditDetailResponse>(ownerDetail))
            .Changes.Single(change => change.Name == "CurrentRentalAmount")
            .After.ShouldBe("987654");
    }

    [Test]
    public async Task HealthyPostgreSqlShouldMakeReadinessAndLivenessHealthyWithRoomsRegistered()
    {
        using var live = await FunctionalTestSetup.Client.GetAsync("/health/live");
        using var ready = await FunctionalTestSetup.Client.GetAsync("/health/ready");
        live.StatusCode.ShouldBe(HttpStatusCode.OK);
        ready.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ready.Content.ReadAsStringAsync()).ShouldBe("Healthy");
    }
}
