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
using BHMS_Backend.Application.Properties.Rooms.Commands.CreateRoom;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Application.FunctionalTests.Properties;

public sealed class RoomHierarchyTests : TestBase
{
    [TestCase(0, RoomStatus.Available)]
    [TestCase(1, RoomStatus.Available)]
    [TestCase(2, RoomStatus.Available)]
    [TestCase(0, RoomStatus.PendingMoveIn)]
    [TestCase(1, RoomStatus.PendingMoveIn)]
    [TestCase(2, RoomStatus.PendingMoveIn)]
    [TestCase(0, RoomStatus.Occupied)]
    [TestCase(1, RoomStatus.Occupied)]
    [TestCase(2, RoomStatus.Occupied)]
    [TestCase(0, RoomStatus.Inactive)]
    [TestCase(1, RoomStatus.Inactive)]
    [TestCase(2, RoomStatus.Inactive)]
    public async Task NoninactiveRoomShouldBlockEveryAncestorWhileInactiveRoomAllowsBottomUpClosure(
        int depth,
        RoomStatus status
    )
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var (property, building, floor) = await AddBranchAsync(depth);
        var room = Room.Create(
            property.Id,
            building?.Id,
            floor?.Id,
            "R",
            "Studio",
            null,
            Money.Create(0),
            1,
            status == RoomStatus.Inactive ? RoomStatus.Inactive : RoomStatus.Available
        );
        await TestApp.AddAsync(room);
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            if (status is RoomStatus.PendingMoveIn or RoomStatus.Occupied)
            {
                // Only downstream modules will produce these states; exercise the persisted guard now.
                var canonical = status.ToCanonicalValue();
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE \"Rooms\" SET \"Status\" = {canonical} WHERE \"Id\" = {room.Id}"
                );
            }
        }
        var token = await HierarchyTestSupport.TokenAsync(owner);
        var paths = new List<(string Path, uint Version, Guid Id)>();
        if (floor is not null)
        {
            paths.Add(
                (
                    $"/api/v1/properties/{property.Id}/buildings/{building!.Id}/floors/{floor.Id}",
                    floor.Version,
                    floor.Id
                )
            );
        }
        if (building is not null)
        {
            paths.Add(
                (
                    $"/api/v1/properties/{property.Id}/buildings/{building.Id}",
                    building.Version,
                    building.Id
                )
            );
        }
        paths.Add(($"/api/v1/properties/{property.Id}", property.Version, property.Id));
        foreach (var parent in paths)
        {
            using var response = await HierarchyTestSupport.SendAsync(
                token,
                HttpMethod.Post,
                parent.Path + "/deactivate",
                new { Reason = "Sensitive submitted closure reason", parent.Version }
            );
            if (status == RoomStatus.Inactive)
            {
                response.StatusCode.ShouldBe(
                    HttpStatusCode.OK,
                    await response.Content.ReadAsStringAsync()
                );
            }
            else
            {
                await BuildingHierarchyTests.AssertProblemAsync(
                    response,
                    HttpStatusCode.Conflict,
                    "lifecycle_conflict"
                );
            }
        }
        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var check = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var expected =
            status == RoomStatus.Inactive ? PropertyStatus.Inactive : PropertyStatus.Active;
        (await check.Properties.SingleAsync()).Status.ShouldBe(expected);
        if (building is not null)
        {
            (await check.Buildings.SingleAsync()).Status.ShouldBe(expected);
        }
        if (floor is not null)
        {
            (await check.Floors.SingleAsync()).Status.ShouldBe(expected);
        }
        var audits = await check
            .AuditEvents.Where(item =>
                item.PropertyId == property.Id && item.Action.EndsWith(".deactivate")
            )
            .ToListAsync();
        audits.Count.ShouldBe(paths.Count);
        if (status != RoomStatus.Inactive)
        {
            audits
                .All(item =>
                    item.Outcome == AuditOutcome.Denied
                    && item.ChangesJson == "[]"
                    && item.BusinessReason == null
                    && item.ResourceReference == null
                )
                .ShouldBeTrue();
        }
        else
        {
            audits.All(item => item.Outcome == AuditOutcome.Succeeded).ShouldBeTrue();
        }
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    public async Task AncestorDeactivationAndAvailableRoomCreationShouldHaveOneValidWinner(
        int depth
    )
    {
        await TestApp.RunAsOwnerAsync();
        var (property, building, floor) = await AddBranchAsync(depth);
        var gate = new HierarchyConcurrencyTests.SaveGate();
        var results = await Task.WhenAll(DeactivateAsync(), CreateAsync())
            .WaitAsync(TimeSpan.FromSeconds(30));
        results.Count(error => error is null).ShouldBe(1);
        results.Single(error => error is not null).ShouldBe(ApplicationErrorKind.Concurrency);
        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var status = depth switch
        {
            0 => (await db.Properties.AsNoTracking().SingleAsync()).Status,
            1 => (await db.Buildings.AsNoTracking().SingleAsync()).Status,
            _ => (await db.Floors.AsNoTracking().SingleAsync()).Status,
        };
        var availableRoom = await db.Rooms.AnyAsync(room =>
            room.PropertyId == property.Id && room.Status == RoomStatus.Available
        );
        (status == PropertyStatus.Inactive && availableRoom).ShouldBeFalse();
        (
            await db.AuditEvents.CountAsync(item =>
                item.PropertyId == property.Id && item.Outcome == AuditOutcome.Succeeded
            )
        ).ShouldBe(1);
        (
            await db.AuditEvents.AnyAsync(item =>
                item.PropertyId == property.Id && item.Outcome == AuditOutcome.Denied
            )
        ).ShouldBeFalse();

        async Task<ApplicationErrorKind?> CreateAsync()
        {
            using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
            var services = scope.ServiceProvider;
            var context = new HierarchyConcurrencyTests.PausingContext(
                services.GetRequiredService<IApplicationDbContext>(),
                gate
            );
            var audit = services.GetRequiredService<IAuditService>();
            var classifier = services.GetRequiredService<IDatabaseExceptionClassifier>();
            var handler = new CreateRoomCommandHandler(
                context,
                services.GetRequiredService<IUser>(),
                services.GetRequiredService<IAccessService>(),
                audit,
                classifier,
                services.GetRequiredService<IMapper>(),
                new MutationExecutor(context, classifier, audit)
            );
            var result = await handler.Handle(
                new CreateRoomCommand(
                    property.Id,
                    building?.Id,
                    floor?.Id,
                    "RACE",
                    "Studio",
                    null,
                    0,
                    1,
                    "available"
                ),
                CancellationToken.None
            );
            return result.IsFailure ? result.Error.Kind : null;
        }

        async Task<ApplicationErrorKind?> DeactivateAsync()
        {
            using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
            var services = scope.ServiceProvider;
            var context = new HierarchyConcurrencyTests.PausingContext(
                services.GetRequiredService<IApplicationDbContext>(),
                gate
            );
            var user = services.GetRequiredService<IUser>();
            var access = services.GetRequiredService<IAccessService>();
            var audit = services.GetRequiredService<IAuditService>();
            var mapper = services.GetRequiredService<IMapper>();
            var executor = new MutationExecutor(
                context,
                services.GetRequiredService<IDatabaseExceptionClassifier>(),
                audit
            );
            if (floor is not null)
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
                        building!.Id,
                        floor.Id,
                        false,
                        "Close",
                        floor.Version
                    ),
                    CancellationToken.None
                );
                return result.IsFailure ? result.Error.Kind : null;
            }
            if (building is not null)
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
                        building.Id,
                        false,
                        "Close",
                        building.Version
                    ),
                    CancellationToken.None
                );
                return result.IsFailure ? result.Error.Kind : null;
            }
            var propertyResult = await new SetPropertyStatusCommandHandler(
                context,
                user,
                access,
                services.GetRequiredService<IPropertyScopeResolver>(),
                audit,
                mapper,
                executor
            ).Handle(
                new SetPropertyStatusCommand(property.Id, false, "Close", property.Version),
                CancellationToken.None
            );
            return propertyResult.IsFailure ? propertyResult.Error.Kind : null;
        }
    }

    private static async Task<(Property Property, Building? Building, Floor? Floor)> AddBranchAsync(
        int depth
    )
    {
        var property = await HierarchyTestSupport.AddPropertyAsync("ROOM-HIERARCHY");
        var building =
            depth > 0 ? await HierarchyTestSupport.AddBuildingAsync(property, "B") : null;
        Floor? floor = null;
        if (depth == 2)
        {
            floor = Floor.Create(property.Id, building!.Id, "F", "Floor");
            await TestApp.AddAsync(floor);
        }
        return (property, building, floor);
    }
}
