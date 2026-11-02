using System.Net;
using System.Text.Json;
using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Properties.Rooms.Commands.SetRoomStatus;
using BHMS_Backend.Application.Properties.Rooms.Commands.UpdateRoom;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Web.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Application.FunctionalTests.Properties;

public sealed class RoomMutationTests : TestBase
{
    [Test]
    public async Task UpdateShouldRelocateThroughAllShapesPreserveIdentityAndAuditOnlyChanges()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("ROOM-UPDATE");
        var building = await HierarchyTestSupport.AddBuildingAsync(property, "B");
        var floor = Floor.Create(property.Id, building.Id, "F", "Floor");
        var siblingFloor = Floor.Create(property.Id, building.Id, "F2", "Sibling floor");
        var otherBuilding = await HierarchyTestSupport.AddBuildingAsync(property, "B2");
        var otherFloor = Floor.Create(property.Id, otherBuilding.Id, "F", "Other floor");
        await TestApp.AddAsync(floor);
        await TestApp.AddAsync(siblingFloor);
        await TestApp.AddAsync(otherFloor);
        var manager = await TestApp.RunAsUserAsync(
            "room-editor@local",
            "Testing1234!",
            [Roles.Manager]
        );
        await HierarchyTestSupport.AssignAsync(owner, manager, property, Roles.Manager);
        var token = await HierarchyTestSupport.TokenAsync(manager);
        var room = await AddRoomAsync(property.Id);
        foreach (
            var location in new[]
            {
                (Building: (Guid?)building.Id, Floor: (Guid?)floor.Id),
                (Building: (Guid?)building.Id, Floor: (Guid?)siblingFloor.Id),
                (Building: (Guid?)otherBuilding.Id, Floor: (Guid?)otherFloor.Id),
                (Building: (Guid?)null, Floor: (Guid?)null),
            }
        )
        {
            var oldVersion = room.Version;
            using var response = await HierarchyTestSupport.SendAsync(
                token,
                HttpMethod.Put,
                $"/api/v1/properties/{room.PropertyId}/rooms/{room.Id}",
                new UpdateRoomRequest(
                    " Updated ",
                    200,
                    3,
                    room.Version,
                    30.25m,
                    location.Building,
                    location.Floor
                )
            );
            room = await HierarchyTestSupport.ReadAsync<RoomResponse>(response);
            room.Code.ShouldBe("R");
            room.PropertyId.ShouldBe(property.Id);
            room.BuildingId.ShouldBe(location.Building);
            room.FloorId.ShouldBe(location.Floor);
            room.TypeLabel.ShouldBe("Updated");
            room.Area.ShouldBe(30.25m);
            room.CurrentRentalAmount.ShouldBe(200);
            room.Version.ShouldNotBe(oldVersion);
            using var stale = await HierarchyTestSupport.SendAsync(
                token,
                HttpMethod.Put,
                $"/api/v1/properties/{room.PropertyId}/rooms/{room.Id}",
                new UpdateRoomRequest(
                    "Updated",
                    200,
                    3,
                    oldVersion,
                    30.25m,
                    location.Building,
                    location.Floor
                )
            );
            await BuildingHierarchyTests.AssertProblemAsync(
                stale,
                HttpStatusCode.Conflict,
                "concurrency_conflict"
            );
            (await stale.Content.ReadAsStringAsync()).ShouldNotContain("currentVersion");
        }
        using var noOp = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Put,
            $"/api/v1/properties/{room.PropertyId}/rooms/{room.Id}",
            new UpdateRoomRequest(
                room.TypeLabel,
                room.CurrentRentalAmount,
                room.Capacity,
                room.Version,
                room.Area
            )
        );
        (await HierarchyTestSupport.ReadAsync<RoomResponse>(noOp)).Version.ShouldBe(room.Version);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var success = await db
            .AuditEvents.Where(a =>
                a.ResourceId == room.Id
                && a.Action == AuditAction.UpdateRoom
                && a.Outcome == AuditOutcome.Succeeded
            )
            .ToListAsync();
        success.Count.ShouldBe(5);
        success.All(a => a.PropertyId == property.Id).ShouldBeTrue();
        success.Count(a => a.ChangesJson == "[]").ShouldBe(1);
        (
            await db.AuditEvents.CountAsync(a =>
                a.ResourceId == room.Id && a.ReasonCode == AuditReasonCode.RoomConcurrencyConflict
            )
        ).ShouldBe(4);
        (await db.Rooms.SingleAsync()).Version.ShouldBe(room.Version);
    }

    [TestCase("Capacity")]
    [TestCase("CurrentRentalAmount")]
    [TestCase("Area")]
    [TestCase("TypeLabel")]
    [TestCase("FloorId")]
    [TestCase("Version")]
    public async Task InvalidUpdateShouldReturnFieldErrorsWithoutPartialMutation(string field)
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("ROOM-INVALID-UPDATE");
        var room = await AddRoomAsync(property.Id);
        var request = new UpdateRoomRequest("Changed", 200, 3, room.Version, 20);
        request = field switch
        {
            "Capacity" => request with { Capacity = 0 },
            "CurrentRentalAmount" => request with { CurrentRentalAmount = -1 },
            "Area" => request with { Area = 0.001m },
            "TypeLabel" => request with { TypeLabel = " " },
            "FloorId" => request with { FloorId = Guid.NewGuid() },
            _ => request with { Version = 0 },
        };
        using var response = await HierarchyTestSupport.SendAsync(
            await HierarchyTestSupport.TokenAsync(owner),
            HttpMethod.Put,
            $"/api/v1/properties/{room.PropertyId}/rooms/{room.Id}",
            request
        );
        await BuildingHierarchyTests.AssertProblemAsync(
            response,
            HttpStatusCode.BadRequest,
            "validation_failed"
        );
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        json.RootElement.GetProperty("errors").TryGetProperty(field, out _).ShouldBeTrue();
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await db.Rooms.SingleAsync()).TypeLabel.ShouldBe("Studio");
        (await db.Rooms.SingleAsync()).Version.ShouldBe(room.Version);
        (await db.AuditEvents.AnyAsync(a => a.ResourceId == room.Id)).ShouldBeFalse();
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task HalfPairUpdateShouldReturnFloorErrorWithoutChangingRoomOrAudit(
        bool buildingOnly
    )
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("ROOM-HALF-PAIR-UPDATE");
        var room = await AddRoomAsync(property.Id);
        var request = new UpdateRoomRequest(
            "Changed",
            200,
            3,
            room.Version,
            20,
            buildingOnly ? Guid.NewGuid() : null,
            buildingOnly ? null : Guid.NewGuid()
        );
        using var response = await HierarchyTestSupport.SendAsync(
            await HierarchyTestSupport.TokenAsync(owner),
            HttpMethod.Put,
            $"/api/v1/properties/{property.Id}/rooms/{room.Id}",
            request
        );
        await BuildingHierarchyTests.AssertProblemAsync(
            response,
            HttpStatusCode.BadRequest,
            "validation_failed"
        );
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        json.RootElement.GetProperty("errors")
            .EnumerateObject()
            .Select(error => error.Name)
            .ShouldBe(["FloorId"]);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await db.Rooms.SingleAsync();
        persisted.TypeLabel.ShouldBe(room.TypeLabel);
        persisted.CurrentRentalPrice.Amount.ShouldBe(room.CurrentRentalAmount);
        persisted.Capacity.ShouldBe(room.Capacity);
        persisted.Area.ShouldBe(room.Area);
        persisted.BuildingId.ShouldBeNull();
        persisted.FloorId.ShouldBeNull();
        persisted.Version.ShouldBe(room.Version);
        (await db.AuditEvents.AnyAsync(a => a.ResourceId == room.Id)).ShouldBeFalse();
    }

    [TestCase("property")]
    [TestCase("building")]
    [TestCase("floor")]
    [TestCase("cross_property")]
    [TestCase("cross_building")]
    public async Task UpdateShouldRejectInactiveOrMismatchedTargetBranches(string scenario)
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("ROOM-BRANCH-UPDATE");
        var building = await HierarchyTestSupport.AddBuildingAsync(property, "B");
        var floor = Floor.Create(property.Id, building.Id, "F", "Floor");
        await TestApp.AddAsync(floor);
        var room = await AddRoomAsync(property.Id, status: RoomStatus.Inactive);
        Guid? buildingId = building.Id;
        Guid? floorId = floor.Id;
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            if (scenario == "property")
            {
                (await db.Properties.SingleAsync()).Deactivate();
            }
            else if (scenario == "building")
            {
                (await db.Buildings.SingleAsync()).Deactivate();
            }
            else if (scenario == "floor")
            {
                (await db.Floors.SingleAsync()).Deactivate();
            }
            else if (scenario == "cross_property")
            {
                var other = Property.Create("OTHER", "Other");
                var outside = Building.Create(other.Id, "B", "B");
                db.Properties.Add(other);
                db.Buildings.Add(outside);
                buildingId = outside.Id;
                floorId = floor.Id;
            }
            else
            {
                var sibling = Building.Create(property.Id, "B2", "Sibling");
                db.Buildings.Add(sibling);
                buildingId = sibling.Id;
            }
            await db.SaveChangesAsync();
        }
        using var response = await HierarchyTestSupport.SendAsync(
            await HierarchyTestSupport.TokenAsync(owner),
            HttpMethod.Put,
            $"/api/v1/properties/{room.PropertyId}/rooms/{room.Id}",
            new UpdateRoomRequest("Changed", 200, 3, room.Version, null, buildingId, floorId)
        );
        await BuildingHierarchyTests.AssertProblemAsync(
            response,
            scenario.StartsWith("cross", StringComparison.Ordinal)
                ? HttpStatusCode.NotFound
                : HttpStatusCode.Conflict,
            scenario.StartsWith("cross", StringComparison.Ordinal)
                ? "resource_not_found"
                : "lifecycle_conflict"
        );
        using var check = FunctionalTestSetup.ScopeFactory.CreateScope();
        (
            await check
                .ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .Rooms.SingleAsync()
        ).TypeLabel.ShouldBe("Studio");
    }

    [Test]
    public async Task LifecycleShouldRequireReasonsVersionsActiveAncestorsAndMinimizedDenials()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var token = await HierarchyTestSupport.TokenAsync(owner);
        var property = await HierarchyTestSupport.AddPropertyAsync("ROOM-LIFECYCLE");
        var room = await AddRoomAsync(property.Id);
        using var invalid = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            $"/api/v1/properties/{room.PropertyId}/rooms/{room.Id}/deactivate",
            new RoomLifecycleRequest(" ", room.Version)
        );
        await BuildingHierarchyTests.AssertProblemAsync(
            invalid,
            HttpStatusCode.BadRequest,
            "validation_failed"
        );
        using var deactivate = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            $"/api/v1/properties/{room.PropertyId}/rooms/{room.Id}/deactivate",
            new RoomLifecycleRequest(" Close ", room.Version)
        );
        var inactive = await HierarchyTestSupport.ReadAsync<RoomResponse>(deactivate);
        inactive.Status.ShouldBe("inactive");
        inactive.Version.ShouldNotBe(room.Version);
        using var stale = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            $"/api/v1/properties/{room.PropertyId}/rooms/{room.Id}/reactivate",
            new RoomLifecycleRequest("secret stale reason", room.Version)
        );
        await BuildingHierarchyTests.AssertProblemAsync(
            stale,
            HttpStatusCode.Conflict,
            "concurrency_conflict"
        );
        using var repeat = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            $"/api/v1/properties/{room.PropertyId}/rooms/{room.Id}/deactivate",
            new RoomLifecycleRequest("secret repeated reason", inactive.Version)
        );
        await BuildingHierarchyTests.AssertProblemAsync(
            repeat,
            HttpStatusCode.Conflict,
            "lifecycle_conflict"
        );
        using var activate = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            $"/api/v1/properties/{room.PropertyId}/rooms/{room.Id}/reactivate",
            new RoomLifecycleRequest("Resume", inactive.Version)
        );
        var active = await HierarchyTestSupport.ReadAsync<RoomResponse>(activate);
        active.Status.ShouldBe("available");
        using var stop = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            $"/api/v1/properties/{room.PropertyId}/rooms/{room.Id}/deactivate",
            new RoomLifecycleRequest("Close", active.Version)
        );
        inactive = await HierarchyTestSupport.ReadAsync<RoomResponse>(stop);
        using (var change = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var context = change.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            (await context.Properties.SingleAsync()).Deactivate();
            await context.SaveChangesAsync();
        }
        using var parent = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            $"/api/v1/properties/{room.PropertyId}/rooms/{room.Id}/reactivate",
            new RoomLifecycleRequest("secret inactive parent", inactive.Version)
        );
        await BuildingHierarchyTests.AssertProblemAsync(
            parent,
            HttpStatusCode.Conflict,
            "lifecycle_conflict"
        );
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var audits = await db.AuditEvents.Where(a => a.ResourceId == room.Id).ToListAsync();
        audits.Count(a => a.Outcome == AuditOutcome.Succeeded).ShouldBe(3);
        audits
            .Where(a => a.Outcome == AuditOutcome.Succeeded)
            .All(a =>
                a.BusinessReason is not null
                && a.ResourceReference == "R"
                && a.PropertyId == property.Id
            )
            .ShouldBeTrue();
        audits
            .Where(a => a.Outcome == AuditOutcome.Denied)
            .All(a =>
                a.BusinessReason == null && a.ChangesJson == "[]" && a.ResourceReference == null
            )
            .ShouldBeTrue();
    }

    [TestCase("update")]
    [TestCase("deactivate")]
    [TestCase("reactivate")]
    public async Task ScopedAuthorizationShouldRunBeforeFieldValidationAndNotDiscloseHiddenRooms(
        string operation
    )
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("ROOM-AUTH");
        var outside = await HierarchyTestSupport.AddPropertyAsync("ROOM-OUTSIDE");
        var own = await AddRoomAsync(property.Id);
        var hidden = await AddRoomAsync(outside.Id);
        var user = await TestApp.RunAsUserAsync(
            "room-readonly@local",
            "Testing1234!",
            [Roles.CashierAccountant]
        );
        await HierarchyTestSupport.AssignAsync(owner, user, property, Roles.CashierAccountant);
        var token = await HierarchyTestSupport.TokenAsync(user);
        foreach (var target in new[] { own.Id, hidden.Id, Guid.NewGuid() })
        {
            var method = operation == "update" ? HttpMethod.Put : HttpMethod.Post;
            var requestedProperty = target == own.Id ? property.Id : outside.Id;
            var path =
                $"/api/v1/properties/{requestedProperty}/rooms/{target}"
                + (operation == "update" ? "" : "/" + operation);
            object body =
                operation == "update"
                    ? new UpdateRoomRequest("", -1, 0, 0)
                    : new RoomLifecycleRequest("", 0);
            using var result = await HierarchyTestSupport.SendAsync(token, method, path, body);
            await BuildingHierarchyTests.AssertProblemAsync(
                result,
                target == own.Id ? HttpStatusCode.Forbidden : HttpStatusCode.NotFound,
                target == own.Id ? "forbidden" : "resource_not_found"
            );
            (await result.Content.ReadAsStringAsync()).ShouldNotContain(hidden.Id.ToString());
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task PostSaveFailureShouldRollbackUpdateAndLifecycleWithTheirSuccessAudits(
        bool lifecycle
    )
    {
        await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("ROOM-ROLLBACK-MUTATION");
        var room = await AddRoomAsync(property.Id);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var s = scope.ServiceProvider;
        var context = new HierarchyTestSupport.FailAfterSaveContext(
            s.GetRequiredService<IApplicationDbContext>()
        );
        var executor = new MutationExecutor(
            context,
            s.GetRequiredService<IDatabaseExceptionClassifier>(),
            s.GetRequiredService<IAuditService>()
        );
        if (lifecycle)
        {
            var handler = new SetRoomStatusCommandHandler(
                context,
                s.GetRequiredService<IUser>(),
                s.GetRequiredService<IAccessService>(),
                s.GetRequiredService<IAuditService>(),
                s.GetRequiredService<IMapper>(),
                executor
            );
            await Should.ThrowAsync<InvalidOperationException>(() =>
                handler.Handle(
                    new SetRoomStatusCommand(
                        room.PropertyId,
                        room.Id,
                        false,
                        "Close",
                        room.Version
                    ),
                    CancellationToken.None
                )
            );
        }
        else
        {
            var handler = new UpdateRoomCommandHandler(
                context,
                s.GetRequiredService<IUser>(),
                s.GetRequiredService<IAccessService>(),
                s.GetRequiredService<IAuditService>(),
                s.GetRequiredService<IMapper>(),
                executor
            );
            await Should.ThrowAsync<InvalidOperationException>(() =>
                handler.Handle(
                    new UpdateRoomCommand(
                        room.PropertyId,
                        room.Id,
                        "Changed",
                        null,
                        200,
                        3,
                        null,
                        null,
                        room.Version
                    ),
                    CancellationToken.None
                )
            );
        }
        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await db.Rooms.SingleAsync();
        persisted.TypeLabel.ShouldBe("Studio");
        persisted.Status.ShouldBe(RoomStatus.Available);
        persisted.Version.ShouldBe(room.Version);
        (await db.AuditEvents.AnyAsync(a => a.ResourceId == room.Id)).ShouldBeFalse();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task StaleLifecycleVersionShouldBeRejectedBeforeStateOrNoOpChecks(bool reactivate)
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("ROOM-STALE-LIFECYCLE");
        var room = await AddRoomAsync(
            property.Id,
            status: reactivate ? RoomStatus.Inactive : RoomStatus.Available
        );
        var token = await HierarchyTestSupport.TokenAsync(owner);
        using var update = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Put,
            $"/api/v1/properties/{room.PropertyId}/rooms/{room.Id}",
            new UpdateRoomRequest("Updated", 200, 3, room.Version)
        );
        var current = await HierarchyTestSupport.ReadAsync<RoomResponse>(update);
        using var stale = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            $"/api/v1/properties/{room.PropertyId}/rooms/{room.Id}/"
                + (reactivate ? "reactivate" : "deactivate"),
            new RoomLifecycleRequest("Do not retain rejected reason", room.Version)
        );
        await BuildingHierarchyTests.AssertProblemAsync(
            stale,
            HttpStatusCode.Conflict,
            "concurrency_conflict"
        );
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await db.Rooms.SingleAsync();
        persisted.Version.ShouldBe(current.Version);
        persisted.Status.ToCanonicalValue().ShouldBe(current.Status);
    }

    internal static async Task<RoomResponse> AddRoomAsync(
        Guid propertyId,
        Guid? buildingId = null,
        Guid? floorId = null,
        string code = "R",
        RoomStatus status = RoomStatus.Available
    )
    {
        var room = Room.Create(
            propertyId,
            buildingId,
            floorId,
            code,
            "Studio",
            null,
            Money.Create(100),
            2,
            status
        );
        await TestApp.AddAsync(room);
        return new RoomResponse(
            room.Id,
            propertyId,
            buildingId,
            floorId,
            code,
            "Studio",
            null,
            100,
            2,
            status.ToCanonicalValue(),
            room.Version
        );
    }
}
