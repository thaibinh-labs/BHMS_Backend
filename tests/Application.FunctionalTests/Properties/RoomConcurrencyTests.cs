using System.Net;
using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Commands.SetPropertyStatus;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.SetBuildingStatus;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.SetFloorStatus;
using BHMS_Backend.Application.Properties.Rooms.Commands.SetRoomStatus;
using BHMS_Backend.Application.Properties.Rooms.Commands.UpdateRoom;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Web.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Application.FunctionalTests.Properties;

public sealed class RoomConcurrencyTests : TestBase
{
    [TestCase("property")]
    [TestCase("building")]
    [TestCase("floor")]
    [TestCase("room")]
    public async Task ConcurrentNormalizedDuplicatesShouldHaveOneCreatedAndOneDuplicate(
        string resource
    )
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var token = await HierarchyTestSupport.TokenAsync(owner);
        var property = await HierarchyTestSupport.AddPropertyAsync("ROOM-DUPLICATE-RACE");
        var building = await HierarchyTestSupport.AddBuildingAsync(property, "B");
        var path = resource switch
        {
            "property" => "/api/v1/properties",
            "building" => $"/api/v1/properties/{property.Id}/buildings",
            "floor" => $"/api/v1/properties/{property.Id}/buildings/{building.Id}/floors",
            _ => $"/api/v1/properties/{property.Id}/rooms",
        };
        object Body(string code) =>
            resource == "room"
                ? new
                {
                    Code = code,
                    TypeLabel = "Studio",
                    CurrentRentalAmount = 0,
                    Capacity = 1,
                    Status = "available",
                }
                : new { Code = code, Name = "Name" };
        var responses = await Task.WhenAll(
            HierarchyTestSupport.SendAsync(token, HttpMethod.Post, path, Body("RACE")),
            HierarchyTestSupport.SendAsync(token, HttpMethod.Post, path, Body(" race "))
        );
        try
        {
            responses
                .Select(r => r.StatusCode)
                .ShouldBe([HttpStatusCode.Created, HttpStatusCode.Conflict], ignoreOrder: true);
            await BuildingHierarchyTests.AssertProblemAsync(
                responses.Single(r => r.StatusCode == HttpStatusCode.Conflict),
                HttpStatusCode.Conflict,
                "duplicate_resource"
            );
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    [Test]
    public async Task ConcurrentUpdatesWithOneVersionShouldCommitOneValueAndOneSuccessAudit()
    {
        await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("ROOM-WRITE-RACE");
        var room = await RoomMutationTests.AddRoomAsync(property.Id);
        var gate = new HierarchyConcurrencyTests.SaveGate();
        var results = await Task.WhenAll(UpdateAsync("First"), UpdateAsync("Second"))
            .WaitAsync(TimeSpan.FromSeconds(30));
        results.Count(r => r is null).ShouldBe(1);
        results.Single(r => r is not null).ShouldBe(ApplicationErrorKind.Concurrency);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await db.Rooms.SingleAsync()).TypeLabel.ShouldBeOneOf("First", "Second");
        (
            await db.AuditEvents.CountAsync(a =>
                a.ResourceId == room.Id && a.Outcome == AuditOutcome.Succeeded
            )
        ).ShouldBe(1);
        (
            await db.AuditEvents.AnyAsync(a =>
                a.ResourceId == room.Id && a.Outcome == AuditOutcome.Denied
            )
        ).ShouldBeFalse();
        async Task<ApplicationErrorKind?> UpdateAsync(string label)
        {
            using var current = FunctionalTestSetup.ScopeFactory.CreateScope();
            var s = current.ServiceProvider;
            var context = new HierarchyConcurrencyTests.PausingContext(
                s.GetRequiredService<IApplicationDbContext>(),
                gate
            );
            var result = await new UpdateRoomCommandHandler(
                context,
                s.GetRequiredService<IUser>(),
                s.GetRequiredService<IAccessService>(),
                s.GetRequiredService<IAuditService>(),
                s.GetRequiredService<IMapper>(),
                Executor(s, context)
            ).Handle(
                new UpdateRoomCommand(
                    room.PropertyId,
                    room.Id,
                    label,
                    null,
                    200,
                    3,
                    null,
                    null,
                    room.Version
                ),
                CancellationToken.None
            );
            return result.IsFailure ? result.Error.Kind : null;
        }
    }

    [TestCase(0, false)]
    [TestCase(2, false)]
    [TestCase(2, true)]
    public async Task ParentClosureVersusReactivationOrRelocationShouldPreserveActiveAncestry(
        int depth,
        bool relocate
    )
    {
        await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("ROOM-PARENT-RACE");
        var target =
            depth > 0 ? await HierarchyTestSupport.AddBuildingAsync(property, "TARGET") : null;
        Floor? floor = null;
        if (depth == 2)
        {
            floor = Floor.Create(property.Id, target!.Id, "F", "Floor");
            await TestApp.AddAsync(floor);
        }
        var source = relocate
            ? await HierarchyTestSupport.AddBuildingAsync(property, "SOURCE")
            : null;
        Floor? sourceFloor = null;
        if (source is not null)
        {
            sourceFloor = Floor.Create(property.Id, source.Id, "F", "Source floor");
            await TestApp.AddAsync(sourceFloor);
        }
        var room = await RoomMutationTests.AddRoomAsync(
            property.Id,
            relocate ? source!.Id : target?.Id,
            relocate ? sourceFloor!.Id : floor?.Id,
            status: relocate ? RoomStatus.Available : RoomStatus.Inactive
        );
        var gate = new HierarchyConcurrencyTests.SaveGate();
        var results = await Task.WhenAll(ChangeRoomAsync(), CloseParentAsync())
            .WaitAsync(TimeSpan.FromSeconds(30));
        results.Count(r => r is null).ShouldBe(1);
        results.Single(r => r is not null).ShouldBe(ApplicationErrorKind.Concurrency);
        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await db.Rooms.SingleAsync();
        var parentStatus = depth switch
        {
            0 => (await db.Properties.SingleAsync()).Status,
            1 => (await db.Buildings.SingleAsync(b => b.Id == target!.Id)).Status,
            _ => (await db.Floors.SingleAsync(f => f.Id == floor!.Id)).Status,
        };
        var inTarget = persisted.BuildingId == target?.Id && persisted.FloorId == floor?.Id;
        (
            inTarget
            && persisted.Status != RoomStatus.Inactive
            && parentStatus == PropertyStatus.Inactive
        ).ShouldBeFalse();
        (
            await db.AuditEvents.CountAsync(a =>
                a.PropertyId == property.Id && a.Outcome == AuditOutcome.Succeeded
            )
        ).ShouldBe(1);
        async Task<ApplicationErrorKind?> ChangeRoomAsync()
        {
            using var current = FunctionalTestSetup.ScopeFactory.CreateScope();
            var s = current.ServiceProvider;
            var context = new HierarchyConcurrencyTests.PausingContext(
                s.GetRequiredService<IApplicationDbContext>(),
                gate
            );
            if (relocate)
            {
                var result = await new UpdateRoomCommandHandler(
                    context,
                    s.GetRequiredService<IUser>(),
                    s.GetRequiredService<IAccessService>(),
                    s.GetRequiredService<IAuditService>(),
                    s.GetRequiredService<IMapper>(),
                    Executor(s, context)
                ).Handle(
                    new UpdateRoomCommand(
                        room.PropertyId,
                        room.Id,
                        "Studio",
                        null,
                        100,
                        2,
                        target!.Id,
                        floor?.Id,
                        room.Version
                    ),
                    CancellationToken.None
                );
                return result.IsFailure ? result.Error.Kind : null;
            }
            var status = await new SetRoomStatusCommandHandler(
                context,
                s.GetRequiredService<IUser>(),
                s.GetRequiredService<IAccessService>(),
                s.GetRequiredService<IAuditService>(),
                s.GetRequiredService<IMapper>(),
                Executor(s, context)
            ).Handle(
                new SetRoomStatusCommand(room.PropertyId, room.Id, true, "Resume", room.Version),
                CancellationToken.None
            );
            return status.IsFailure ? status.Error.Kind : null;
        }
        async Task<ApplicationErrorKind?> CloseParentAsync()
        {
            using var current = FunctionalTestSetup.ScopeFactory.CreateScope();
            var s = current.ServiceProvider;
            var context = new HierarchyConcurrencyTests.PausingContext(
                s.GetRequiredService<IApplicationDbContext>(),
                gate
            );
            var user = s.GetRequiredService<IUser>();
            var access = s.GetRequiredService<IAccessService>();
            var audit = s.GetRequiredService<IAuditService>();
            var mapper = s.GetRequiredService<IMapper>();
            var executor = Executor(s, context);
            if (depth == 2)
            {
                var result = await new SetFloorStatusCommandHandler(
                    context,
                    user,
                    access,
                    audit,
                    mapper,
                    executor
                ).Handle(
                    new SetFloorStatusCommand(
                        property.Id,
                        target!.Id,
                        floor!.Id,
                        false,
                        "Close",
                        floor.Version
                    ),
                    CancellationToken.None
                );
                return result.IsFailure ? result.Error.Kind : null;
            }
            if (depth == 1)
            {
                var result = await new SetBuildingStatusCommandHandler(
                    context,
                    user,
                    access,
                    audit,
                    mapper,
                    executor
                ).Handle(
                    new SetBuildingStatusCommand(
                        property.Id,
                        target!.Id,
                        false,
                        "Close",
                        target.Version
                    ),
                    CancellationToken.None
                );
                return result.IsFailure ? result.Error.Kind : null;
            }
            var outcome = await new SetPropertyStatusCommandHandler(
                context,
                user,
                access,
                s.GetRequiredService<IPropertyScopeResolver>(),
                audit,
                mapper,
                executor
            ).Handle(
                new SetPropertyStatusCommand(property.Id, false, "Close", property.Version),
                CancellationToken.None
            );
            return outcome.IsFailure ? outcome.Error.Kind : null;
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task ActiveFloorShouldBlockBuildingClosureBeforeRoomReactivationOrRelocation(
        bool relocate
    )
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("ROOM-BUILDING-CLOSURE");
        var building = await HierarchyTestSupport.AddBuildingAsync(property, "B");
        var floor = Floor.Create(property.Id, building.Id, "F", "Floor");
        await TestApp.AddAsync(floor);
        var room = await RoomMutationTests.AddRoomAsync(
            property.Id,
            relocate ? null : building.Id,
            relocate ? null : floor.Id,
            status: relocate ? RoomStatus.Available : RoomStatus.Inactive
        );
        var token = await HierarchyTestSupport.TokenAsync(owner);
        using var closure = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            $"/api/v1/properties/{property.Id}/buildings/{building.Id}/deactivate",
            new { Reason = "Close", building.Version }
        );
        await BuildingHierarchyTests.AssertProblemAsync(
            closure,
            HttpStatusCode.Conflict,
            "lifecycle_conflict"
        );
        using var changed = relocate
            ? await HierarchyTestSupport.SendAsync(
                token,
                HttpMethod.Put,
                $"/api/v1/properties/{property.Id}/rooms/{room.Id}",
                new UpdateRoomRequest("Studio", 100, 2, room.Version, null, building.Id, floor.Id)
            )
            : await HierarchyTestSupport.SendAsync(
                token,
                HttpMethod.Post,
                $"/api/v1/properties/{property.Id}/rooms/{room.Id}/reactivate",
                new RoomLifecycleRequest("Resume", room.Version)
            );
        var result = await HierarchyTestSupport.ReadAsync<RoomResponse>(changed);
        result.BuildingId.ShouldBe(building.Id);
        result.FloorId.ShouldBe(floor.Id);
        result.Status.ShouldBe("available");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await db.Buildings.SingleAsync()).Status.ShouldBe(PropertyStatus.Active);
        (await db.Floors.SingleAsync()).Status.ShouldBe(PropertyStatus.Active);
    }

    private static MutationExecutor Executor(
        IServiceProvider services,
        IApplicationDbContext context
    ) =>
        new(
            context,
            services.GetRequiredService<IDatabaseExceptionClassifier>(),
            services.GetRequiredService<IAuditService>()
        );
}
