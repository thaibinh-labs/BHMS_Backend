using System.Net;
using System.Text.Json;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using BHMS_Backend.Web.Contracts;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Application.FunctionalTests.Properties;

public sealed class RoomPropertyContextTests : TestBase
{
    [TestCase("detail")]
    [TestCase("update")]
    [TestCase("deactivate")]
    [TestCase("reactivate")]
    public async Task ActorManagingBothPropertiesMustNotOperateOnRoomOutsideRequestedContext(
        string operation
    )
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var a = await HierarchyTestSupport.AddPropertyAsync("CONTEXT-A");
        var b = await HierarchyTestSupport.AddPropertyAsync("CONTEXT-B");
        var room = await RoomMutationTests.AddRoomAsync(
            b.Id,
            code: "PRIVATE-ROOM-SNAPSHOT",
            status: operation == "reactivate" ? RoomStatus.Inactive : RoomStatus.Available
        );
        var user = await TestApp.RunAsUserAsync("both-properties@local", "Testing1234!", []);
        using (var setup = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var services = setup.ServiceProvider;
            var access = services.GetRequiredService<IAccessReader>();
            var role = (
                await services
                    .GetRequiredService<RoleManager<ApplicationRole>>()
                    .FindByNameAsync(Roles.Manager)
            )!;
            (
                await access.SetUserAccessAsync(
                    owner,
                    user,
                    await access.GetAccessVersionAsync(user),
                    false,
                    [
                        new PropertyAccessAssignment(a.Id, role.Name!),
                        new PropertyAccessAssignment(b.Id, role.Name!),
                    ]
                )
            ).ShouldSucceed();
        }
        var path = $"/api/v1/properties/{a.Id}/rooms/{room.Id}";
        var method =
            operation is "list" or "detail" ? HttpMethod.Get
            : operation is "update" or "deactivate" or "reactivate" ? HttpMethod.Put
            : HttpMethod.Post;
        object? body =
            operation == "detail" ? null
            : operation == "update"
                ? new UpdateRoomRequest("Do not retain", 987654, 3, room.Version)
            : new RoomStatusRequest(operation == "reactivate", "Do not retain", room.Version);
        if (operation is "deactivate" or "reactivate")
        {
            path += "/status";
        }
        using var response = await HierarchyTestSupport.SendAsync(
            await HierarchyTestSupport.TokenAsync(user),
            method,
            path,
            body
        );
        await BuildingHierarchyTests.AssertProblemAsync(
            response,
            HttpStatusCode.NotFound,
            "resource_not_found"
        );
        var json = await response.Content.ReadAsStringAsync();
        json.ShouldNotContain(b.Id.ToString());
        json.ShouldNotContain(room.Code);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await db.Rooms.SingleAsync(candidate => candidate.Id == room.Id);
        persisted.Version.ShouldBe(room.Version);
        persisted.TypeLabel.ShouldBe(room.TypeLabel);
        persisted.Status.ToCanonicalValue().ShouldBe(room.Status);
        var audits = await db.AuditEvents.Where(item => item.ResourceId == room.Id).ToListAsync();
        audits.Count.ShouldBe(operation == "detail" ? 0 : 1);
        foreach (var audit in audits)
        {
            audit.Outcome.ShouldBe(AuditOutcome.Denied);
            audit.PropertyId.ShouldBe(a.Id);
            audit.ReasonCode.ShouldBe(AuditReasonCode.TargetNotFound);
            audit.BusinessReason.ShouldBeNull();
            audit.ResourceReference.ShouldBeNull();
            audit.ChangesJson.ShouldBe("[]");
        }
    }

    [Test]
    public async Task NestedListMustAuthorizePropertyBeforeValidation()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var a = await HierarchyTestSupport.AddPropertyAsync("LIST-CONTEXT-A");
        var b = await HierarchyTestSupport.AddPropertyAsync("LIST-CONTEXT-B");
        var room = await RoomMutationTests.AddRoomAsync(a.Id);
        await RoomMutationTests.AddRoomAsync(b.Id);
        var user = await TestApp.RunAsUserAsync("context-reader@local", "Testing1234!", []);
        await HierarchyTestSupport.AssignAsync(owner, user, a, Roles.CashierAccountant);
        var token = await HierarchyTestSupport.TokenAsync(user);
        using var visible = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Get,
            $"/api/v1/properties/{a.Id}/rooms"
        );
        var page = await HierarchyTestSupport.ReadAsync<PageResponse<RoomReadResponse>>(visible);
        page.TotalCount.ShouldBe(1);
        page.Items.Single().Id.ShouldBe(room.Id);
        foreach (var id in new[] { b.Id, Guid.NewGuid() })
        {
            using var hidden = await HierarchyTestSupport.SendAsync(
                token,
                HttpMethod.Get,
                $"/api/v1/properties/{id}/rooms?page=0"
            );
            await BuildingHierarchyTests.AssertProblemAsync(
                hidden,
                HttpStatusCode.NotFound,
                "resource_not_found"
            );
        }
        using var empty = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Get,
            $"/api/v1/properties/{a.Id}/rooms?buildingId={Guid.NewGuid()}"
        );
        (
            await HierarchyTestSupport.ReadAsync<PageResponse<RoomReadResponse>>(empty)
        ).TotalCount.ShouldBe(0);
        using var invalid = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Get,
            $"/api/v1/properties/{a.Id}/rooms?page=0"
        );
        await BuildingHierarchyTests.AssertProblemAsync(
            invalid,
            HttpStatusCode.BadRequest,
            "validation_failed"
        );
        using var json = JsonDocument.Parse(await invalid.Content.ReadAsStringAsync());
        json.RootElement.GetProperty("errors").TryGetProperty("Page", out _).ShouldBeTrue();
    }

    [Test]
    public async Task CreationMustUseRoutePropertyAndRemovedFlatRoutesMustNotExecute()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var a = await HierarchyTestSupport.AddPropertyAsync("CREATE-CONTEXT-A");
        var b = await HierarchyTestSupport.AddPropertyAsync("CREATE-CONTEXT-B");
        var token = await HierarchyTestSupport.TokenAsync(owner);
        // The Property comes from the route only; a body that names one is rejected, not ignored.
        using var withProperty = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            $"/api/v1/properties/{a.Id}/rooms",
            new
            {
                propertyId = b.Id,
                code = "BODY",
                typeLabel = "Studio",
                currentRentalAmount = 0,
                capacity = 1,
                status = "available",
            }
        );
        withProperty.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var created = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            $"/api/v1/properties/{a.Id}/rooms",
            new
            {
                code = "ROUTE",
                typeLabel = "Studio",
                currentRentalAmount = 0,
                capacity = 1,
                status = "available",
            }
        );
        var room = await HierarchyTestSupport.ReadAsync<RoomResponse>(
            created,
            HttpStatusCode.Created
        );
        room.PropertyId.ShouldBe(a.Id);
        created.Headers.Location!.ToString().ShouldBe($"/api/v1/properties/{a.Id}/rooms/{room.Id}");
        foreach (
            var operation in new[]
            {
                "list",
                "create",
                "detail",
                "update",
                "deactivate",
                "reactivate",
            }
        )
        {
            var path = operation is "list" or "create"
                ? "/api/v1/rooms"
                : $"/api/v1/rooms/{room.Id}";
            var method =
                operation is "list" or "detail" ? HttpMethod.Get
                : operation == "update" ? HttpMethod.Put
                : HttpMethod.Post;
            if (operation is "deactivate" or "reactivate")
            {
                path += "/" + operation;
            }
            using var removed = await HierarchyTestSupport.SendAsync(token, method, path);
            removed.IsSuccessStatusCode.ShouldBeFalse();
        }
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await db.Rooms.SingleAsync()).Version.ShouldBe(room.Version);
        (
            await db.AuditEvents.CountAsync(item =>
                item.ResourceId == room.Id && item.Outcome == AuditOutcome.Succeeded
            )
        ).ShouldBe(1);
    }
}
