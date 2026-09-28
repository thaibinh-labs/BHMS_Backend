using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Properties.Commands.PropertyLifecycle;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Application.Properties.Queries;
using BHMS_Backend.Application.Properties;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace BHMS_Backend.Application.FunctionalTests.Properties;

public sealed class PropertyManagementTests : TestBase
{
    private const string Password = "PropertyTests1234!";

    [Test]
    public async Task ConcurrentNormalizedRoomDuplicateHasOneWinnerAndStableConflict()
    {
        var owner = await CreateUserAndTokenAsync("room-duplicate-owner@local", Roles.Owner);
        var managerId = await CreateUserAsync("room-duplicate-manager@local", Roles.Manager);
        var property = await AddPropertyAsync("ROOM-DUP-P", "Duplicate Room House");
        await AssignScopesAsync(owner.UserId, managerId, [property.Id]);
        var manager = await LoginAsync("room-duplicate-manager@local");

        var responses = await Task.WhenAll(
            SendJsonAsync(manager, HttpMethod.Post, "/api/v1/rooms", new
            {
                PropertyId = property.Id, BuildingId = (Guid?)null, FloorId = (Guid?)null,
                Code = "  r-01 ", TypeLabel = "Studio", Area = (decimal?)null,
                CurrentRentAmount = 100L, Currency = "VND", Capacity = 1, Status = "available",
            }),
            SendJsonAsync(manager, HttpMethod.Post, "/api/v1/rooms", new
            {
                PropertyId = property.Id, BuildingId = (Guid?)null, FloorId = (Guid?)null,
                Code = "R-01", TypeLabel = "Studio", Area = (decimal?)null,
                CurrentRentAmount = 100L, Currency = "VND", Capacity = 1, Status = "available",
            }));

        try
        {
            responses.Count(response => response.StatusCode == HttpStatusCode.Created).ShouldBe(1);
            var conflict = responses.Single(response => response.StatusCode == HttpStatusCode.Conflict);
            using var problem = JsonDocument.Parse(await conflict.Content.ReadAsStringAsync());
            problem.RootElement.GetProperty("code").GetString().ShouldBe("duplicate_resource");

            var created = (await responses.Single(response => response.StatusCode == HttpStatusCode.Created)
                .Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.RoomDto>())!;
            var concurrentUpdates = await Task.WhenAll(
                SendJsonAsync(manager, HttpMethod.Put, $"/api/v1/rooms/{created.Id:D}", new
                {
                    TypeLabel = "Winner A", Area = (decimal?)null, CurrentRentAmount = 101L,
                    Capacity = 1, BuildingId = (Guid?)null, FloorId = (Guid?)null, Version = created.Version,
                }),
                SendJsonAsync(manager, HttpMethod.Put, $"/api/v1/rooms/{created.Id:D}", new
                {
                    TypeLabel = "Winner B", Area = (decimal?)null, CurrentRentAmount = 102L,
                    Capacity = 1, BuildingId = (Guid?)null, FloorId = (Guid?)null, Version = created.Version,
                }));
            try
            {
                concurrentUpdates.Count(response => response.StatusCode == HttpStatusCode.OK).ShouldBe(1);
                concurrentUpdates.Count(response => response.StatusCode == HttpStatusCode.Conflict).ShouldBe(1);
                var winningResponse = concurrentUpdates.Single(response => response.StatusCode == HttpStatusCode.OK);
                var winningRoom = (await winningResponse.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.RoomDto>())!;
                using var verifyScope = FunctionalTestSetup.ScopeFactory.CreateScope();
                var verifyContext = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var persisted = await verifyContext.Rooms.AsNoTracking().SingleAsync(room => room.Id == created.Id);
                persisted.TypeLabel.ShouldBe(winningRoom.TypeLabel);
                persisted.CurrentRent.Amount.ShouldBe(winningRoom.CurrentRentAmount);
            }
            finally
            {
                foreach (var response in concurrentUpdates) response.Dispose();
            }

            using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            (await context.Rooms.CountAsync(room => room.PropertyId == property.Id)).ShouldBe(1);
            (await context.AuditEvents.CountAsync(item => item.Action == "property.room.create"
                && item.PropertyId == property.Id && item.Outcome == "Succeeded")).ShouldBe(1);
        }
        finally
        {
            foreach (var response in responses) response.Dispose();
        }
    }

    [Test]
    public async Task ConcurrentPropertyDeactivationAndRoomCreationPreserveActiveDescendantInvariant()
    {
        var owner = await CreateUserAndTokenAsync("room-race-owner@local", Roles.Owner);
        var managerId = await CreateUserAsync("room-race-manager@local", Roles.Manager);
        var property = await AddPropertyAsync("ROOM-RACE-P", "Room Race House");
        await AssignScopesAsync(owner.UserId, managerId, [property.Id]);
        var manager = await LoginAsync("room-race-manager@local");
        var createRoom = SendJsonAsync(manager, HttpMethod.Post, "/api/v1/rooms", new
        {
            PropertyId = property.Id, BuildingId = (Guid?)null, FloorId = (Guid?)null,
            Code = "R-01", TypeLabel = "Studio", Area = (decimal?)null,
            CurrentRentAmount = 100L, Currency = "VND", Capacity = 1, Status = "available",
        });
        var deactivateProperty = PostLifecycleAsync(owner.Token, property.Id, "deactivate",
            property.Version, "Concurrent closure");
        using var createResponse = await createRoom;
        using var propertyResponse = await deactivateProperty;
        createResponse.StatusCode.ShouldBeOneOf(HttpStatusCode.Created, HttpStatusCode.Conflict);
        propertyResponse.StatusCode.ShouldBeOneOf(HttpStatusCode.OK, HttpStatusCode.Conflict);

        using var verifyScope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var currentProperty = await context.Properties.AsNoTracking().SingleAsync(item => item.Id == property.Id);
        var availableRooms = await context.Rooms.AsNoTracking()
            .CountAsync(item => item.PropertyId == property.Id && item.Status == RoomStatus.Available);
        if (currentProperty.Status == PropertyStatus.Inactive)
        {
            availableRooms.ShouldBe(0);
        }
    }

    [Test]
    public async Task RoomCreateUpdateAndLifecycleAuditFailuresRollbackBusinessChanges()
    {
        var ownerId = await TestApp.RunAsUserAsync("room-audit-owner@local", "RoomAuditOwner1234!", [Roles.Owner]);
        var managerId = await CreateUserAsync("room-audit-manager@local", Roles.Manager);
        var property = await AddPropertyAsync("ROOM-AUDIT-P", "Room Audit House");
        await AssignScopesAsync(ownerId, managerId, [property.Id]);
        var room = Room.Create(property.Id, "SAFE-1", "Studio", null, 100L, 1);
        await TestApp.AddAsync(room);

        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var services = scope.ServiceProvider;
            var handler = new CreateRoomCommandHandler(
                services.GetRequiredService<IApplicationDbContext>(), services.GetRequiredService<IUser>(),
                services.GetRequiredService<IAccessService>(), services.GetRequiredService<IPropertyScopeResolver>(),
                services.GetRequiredService<IDatabaseExceptionClassifier>(), new RejectingRoomAuditService());
            await Should.ThrowAsync<InvalidOperationException>(() => handler.Handle(
                new CreateRoomCommand(property.Id, null, null, "ROLLBACK", "Studio", null, 100L, "VND", 1, "available"),
                CancellationToken.None));
        }

        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var services = scope.ServiceProvider;
            var management = new RoomManagementService(
                services.GetRequiredService<IApplicationDbContext>(), services.GetRequiredService<IUser>(),
                services.GetRequiredService<IAccessService>(), services.GetRequiredService<IPropertyScopeResolver>(),
                new RejectingRoomAuditService(), services.GetRequiredService<IDatabaseExceptionClassifier>());
            await Should.ThrowAsync<InvalidOperationException>(() => management.Update(
                new UpdateRoomCommand(room.Id, "Changed", null, 200L, 2, null, null, room.Version), CancellationToken.None));
        }

        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var services = scope.ServiceProvider;
            var management = new RoomManagementService(
                services.GetRequiredService<IApplicationDbContext>(), services.GetRequiredService<IUser>(),
                services.GetRequiredService<IAccessService>(), services.GetRequiredService<IPropertyScopeResolver>(),
                new RejectingRoomAuditService(), services.GetRequiredService<IDatabaseExceptionClassifier>());
            await Should.ThrowAsync<InvalidOperationException>(() => management.Lifecycle(
                new DeactivateRoomCommand(room.Id, room.Version, "Injected audit failure"), CancellationToken.None));
        }

        using var verifyScope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await context.Rooms.CountAsync(item => item.PropertyId == property.Id)).ShouldBe(1);
        var persistedRoom = await context.Rooms.AsNoTracking().SingleAsync(item => item.Id == room.Id);
        persistedRoom.TypeLabel.ShouldBe("Studio");
        persistedRoom.CurrentRent.Amount.ShouldBe(100L);
        persistedRoom.Status.ShouldBe(RoomStatus.Available);
        (await context.AuditEvents.AnyAsync(item => item.ResourceId == room.Id
            && item.Outcome == "Succeeded")).ShouldBeFalse();
    }

    [Test]
    public async Task ScopeRevocationSerializesBehindInFlightRoomMutationAndBlocksTheNextRequest()
    {
        var ownerId = await TestApp.RunAsUserAsync("scope-race-owner@local", "ScopeRaceOwner1234!", [Roles.Owner]);
        var managerId = await CreateUserAsync("scope-race-manager@local", Roles.Manager);
        var property = await AddPropertyAsync("SCOPE-RACE-P", "Scope Race House");
        await AssignScopesAsync(ownerId, managerId, [property.Id]);
        var room = Room.Create(property.Id, "S-01", "Studio", null, 100L, 1);
        await TestApp.AddAsync(room);

        using var mutationScope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var services = mutationScope.ServiceProvider;
        var blockingAudit = new BlockingRoomAuditService(services.GetRequiredService<IAuditService>());
        var management = new RoomManagementService(services.GetRequiredService<IApplicationDbContext>(),
            new FixedRoomUser(managerId), services.GetRequiredService<IAccessService>(),
            services.GetRequiredService<IPropertyScopeResolver>(), blockingAudit,
            services.GetRequiredService<IDatabaseExceptionClassifier>());
        var mutation = management.Update(new UpdateRoomCommand(room.Id, "In-flight update", null, 200L,
            1, null, null, room.Version), CancellationToken.None);
        await blockingAudit.Staged.Task.WaitAsync(TimeSpan.FromSeconds(10));

        var revocationStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var revocation = Task.Run(async () =>
        {
            using var revokeScope = FunctionalTestSetup.ScopeFactory.CreateScope();
            revocationStarted.TrySetResult();
            return await revokeScope.ServiceProvider.GetRequiredService<IAccessService>()
                .SetUserPropertyScopesAsync(ownerId, managerId, Array.Empty<Guid>());
        });
        await revocationStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await Task.Delay(300);
        revocation.IsCompleted.ShouldBeFalse("scope revocation must wait for the transaction holding the authority snapshot");
        blockingAudit.Release.TrySetResult();

        var updated = await mutation;
        updated.TypeLabel.ShouldBe("In-flight update");
        (await revocation).Succeeded.ShouldBeTrue();

        var managerToken = await LoginAsync("scope-race-manager@local");
        using var afterRevocation = await SendJsonAsync(managerToken, HttpMethod.Put, $"/api/v1/rooms/{room.Id:D}", new
        {
            TypeLabel = "Must be hidden", Area = (decimal?)null, CurrentRentAmount = 300L,
            Capacity = 1, BuildingId = (Guid?)null, FloorId = (Guid?)null, Version = updated.Version,
        });
        afterRevocation.StatusCode.ShouldBe(HttpStatusCode.NotFound);

        using var verifyScope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await context.Rooms.AsNoTracking().SingleAsync(item => item.Id == room.Id);
        persisted.TypeLabel.ShouldBe("In-flight update");
        persisted.CurrentRent.Amount.ShouldBe(200L);
        (await context.UserPropertyScopes.AnyAsync(item => item.UserId == managerId
            && item.PropertyId == property.Id && item.IsActive)).ShouldBeFalse();
    }

    [Test]
    public async Task BuildingAndFloorHierarchySupportsScopedCrudAndLifecycleGuards()
    {
        var owner = await CreateUserAndTokenAsync("hierarchy-owner@local", Roles.Owner);
        var managerId = await CreateUserAsync("hierarchy-manager@local", Roles.Manager);
        var property = await AddPropertyAsync("HIER-1", "Hierarchy House");
        var outside = await AddPropertyAsync("HIER-2", "Outside House");
        await AssignScopesAsync(owner.UserId, managerId, [property.Id]);
        var managerToken = await LoginAsync("hierarchy-manager@local");
        var cashierId = await CreateUserAsync("hierarchy-cashier@local", Roles.CashierAccountant);
        await AssignScopesAsync(owner.UserId, cashierId, [property.Id]);
        var cashierToken = await LoginAsync("hierarchy-cashier@local");
        var root = $"/api/v1/properties/{property.Id:D}";
        using var buildingResponse = await SendJsonAsync(managerToken, HttpMethod.Post, $"{root}/buildings", new { Code = " b1 ", Name = " Main " });
        buildingResponse.StatusCode.ShouldBe(HttpStatusCode.Created, await buildingResponse.Content.ReadAsStringAsync());
        var building = (await buildingResponse.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.HierarchyDto>())!;
        building.Code.ShouldBe("b1");
        using var duplicateBuilding = await SendJsonAsync(managerToken, HttpMethod.Post, $"{root}/buildings", new { Code = "B1", Name = "Duplicate" });
        duplicateBuilding.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        using var floorResponse = await SendJsonAsync(managerToken, HttpMethod.Post, $"{root}/buildings/{building.Id:D}/floors", new { Code = " f1 ", Name = " First " });
        floorResponse.StatusCode.ShouldBe(HttpStatusCode.Created, await floorResponse.Content.ReadAsStringAsync());
        var floor = (await floorResponse.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.HierarchyDto>())!;
        floor.BuildingId.ShouldBe(building.Id);
        var originalFloorVersion = floor.Version;
        using var duplicateFloor = await SendJsonAsync(managerToken, HttpMethod.Post, $"{root}/buildings/{building.Id:D}/floors", new { Code = "F1", Name = "Duplicate" });
        duplicateFloor.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        var roomPayload = new { PropertyId = property.Id, BuildingId = (Guid?)null, FloorId = (Guid?)null,
            Code = "ROOM-01", TypeLabel = "Studio", Area = (decimal?)null, CurrentRentAmount = 1_500_000L,
            Currency = "VND", Capacity = 2, Status = "available" };
        using var directRoomResponse = await SendJsonAsync(managerToken, HttpMethod.Post, "/api/v1/rooms", roomPayload);
        directRoomResponse.StatusCode.ShouldBe(HttpStatusCode.Created, await directRoomResponse.Content.ReadAsStringAsync());
        var directRoom = (await directRoomResponse.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.RoomDto>())!;
        directRoom.BuildingId.ShouldBeNull();
        directRoom.Version.ShouldBeGreaterThan(0u);
        var buildingRoomPayload = roomPayload with { Code = "ROOM-02", BuildingId = building.Id };
        using var buildingRoomResponse = await SendJsonAsync(managerToken, HttpMethod.Post, "/api/v1/rooms", buildingRoomPayload);
        buildingRoomResponse.StatusCode.ShouldBe(HttpStatusCode.Created, await buildingRoomResponse.Content.ReadAsStringAsync());
        var floorRoomPayload = roomPayload with { Code = "ROOM-03", BuildingId = building.Id, FloorId = floor.Id };
        using var floorRoomResponse = await SendJsonAsync(managerToken, HttpMethod.Post, "/api/v1/rooms", floorRoomPayload);
        floorRoomResponse.StatusCode.ShouldBe(HttpStatusCode.Created, await floorRoomResponse.Content.ReadAsStringAsync());
        var floorRoom = (await floorRoomResponse.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.RoomDto>())!;
        floorRoom.BuildingId.ShouldBe(building.Id);
        floorRoom.FloorId.ShouldBe(floor.Id);
        using var duplicateRoom = await SendJsonAsync(managerToken, HttpMethod.Post, "/api/v1/rooms", roomPayload with { BuildingId = building.Id });
        duplicateRoom.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        using var floorWithoutBuilding = await SendJsonAsync(managerToken, HttpMethod.Post, "/api/v1/rooms", roomPayload with { Code = "ROOM-04", FloorId = floor.Id });
        floorWithoutBuilding.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var invalidArea = await SendJsonAsync(managerToken, HttpMethod.Post, "/api/v1/rooms", roomPayload with { Code = "ROOM-05", Area = 1.234m });
        invalidArea.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var invalidCapacity = await SendJsonAsync(managerToken, HttpMethod.Post, "/api/v1/rooms", roomPayload with { Code = "ROOM-05", Capacity = 0 });
        invalidCapacity.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var invalidRent = await SendJsonAsync(managerToken, HttpMethod.Post, "/api/v1/rooms", roomPayload with { Code = "ROOM-05", CurrentRentAmount = -1 });
        invalidRent.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var invalidCurrency = await SendJsonAsync(managerToken, HttpMethod.Post, "/api/v1/rooms", roomPayload with { Code = "ROOM-05", Currency = "USD" });
        invalidCurrency.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var invalidType = await SendJsonAsync(managerToken, HttpMethod.Post, "/api/v1/rooms", roomPayload with { Code = "ROOM-05", TypeLabel = " " });
        invalidType.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var invalidCode = await SendJsonAsync(managerToken, HttpMethod.Post, "/api/v1/rooms", roomPayload with { Code = " " });
        invalidCode.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var missingCapability = await SendJsonAsync(cashierToken, HttpMethod.Post, "/api/v1/rooms", roomPayload with { Code = "ROOM-05" });
        missingCapability.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var outOfScopeCreate = await SendJsonAsync(managerToken, HttpMethod.Post, "/api/v1/rooms", roomPayload with { PropertyId = outside.Id, Code = "ROOM-06" });
        outOfScopeCreate.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var outsideRoomCreate = await SendJsonAsync(owner.Token, HttpMethod.Post, "/api/v1/rooms", roomPayload with { PropertyId = outside.Id, Code = "ROOM-OUT" });
        outsideRoomCreate.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var firstPage = await GetAsync(managerToken, "/api/v1/rooms?search=room&page=1&pageSize=2");
        firstPage.StatusCode.ShouldBe(HttpStatusCode.OK, await firstPage.Content.ReadAsStringAsync());
        var firstRoomPage = (await firstPage.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.RoomPage>())!;
        firstRoomPage.TotalCount.ShouldBe(3);
        firstRoomPage.Items.Select(x => x.Code).ShouldBe(["ROOM-01", "ROOM-02"]);
        firstRoomPage.Items.All(x => x.CurrentOccupantCount is null).ShouldBeTrue();
        using var secondPage = await GetAsync(managerToken, "/api/v1/rooms?search=room&page=2&pageSize=2");
        (await secondPage.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.RoomPage>())!.Items.Single().Code.ShouldBe("ROOM-03");
        using var ownerRoomPage = await GetAsync(owner.Token, "/api/v1/rooms?search=room");
        (await ownerRoomPage.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.RoomPage>())!.TotalCount.ShouldBe(4);
        using var scopedAudit = await GetAsync(managerToken,
            "/api/v1/audit-events?resourceType=Room&action=property.room.create&outcome=Succeeded");
        scopedAudit.StatusCode.ShouldBe(HttpStatusCode.OK, await scopedAudit.Content.ReadAsStringAsync());
        var scopedAuditPage = (await scopedAudit.Content.ReadFromJsonAsync<BHMS_Backend.Application.Common.Interfaces.AuditReadPage>())!;
        scopedAuditPage.TotalCount.ShouldBe(3);
        using var globalAudit = await GetAsync(owner.Token,
            "/api/v1/audit-events?resourceType=Room&action=property.room.create&outcome=Succeeded");
        (await globalAudit.Content.ReadFromJsonAsync<BHMS_Backend.Application.Common.Interfaces.AuditReadPage>())!
            .TotalCount.ShouldBe(4);
        using var hiddenAuditProperty = await GetAsync(managerToken,
            $"/api/v1/audit-events?propertyId={outside.Id:D}");
        hiddenAuditProperty.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var auditCapabilityDenied = await GetAsync(cashierToken, "/api/v1/audit-events");
        auditCapabilityDenied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var invalidAuditPage = await GetAsync(managerToken, "/api/v1/audit-events?pageSize=101");
        invalidAuditPage.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var floorFilter = await GetAsync(managerToken, $"/api/v1/rooms?propertyId={property.Id:D}&buildingId={building.Id:D}&floorId={floor.Id:D}&typeLabel=studio&status=available&availableOnly=true");
        var filteredRoomPage = (await floorFilter.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.RoomPage>())!;
        filteredRoomPage.TotalCount.ShouldBe(1);
        filteredRoomPage.Items.Single().FloorCode.ShouldBe("f1");
        filteredRoomPage.Items.Single().IsAvailable.ShouldBeTrue();
        using var roomDetail = await GetAsync(managerToken, $"/api/v1/rooms/{floorRoom.Id:D}");
        roomDetail.StatusCode.ShouldBe(HttpStatusCode.OK);
        var detail = (await roomDetail.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.RoomDetailDto>())!;
        detail.Room.BuildingCode.ShouldBe("b1");
        detail.Room.FloorCode.ShouldBe("f1");
        detail.Occupants.ShouldBeNull();
        detail.ContractHistory.ShouldBeNull();
        detail.Meters.ShouldBeNull();
        using var hiddenRoom = await GetAsync(managerToken, $"/api/v1/rooms/{(await outsideRoomCreate.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.RoomDto>())!.Id:D}");
        using var missingRoom = await GetAsync(managerToken, $"/api/v1/rooms/{Guid.CreateVersion7():D}");
        hiddenRoom.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var hiddenProblem = JsonDocument.Parse(await hiddenRoom.Content.ReadAsStringAsync());
        using var missingProblem = JsonDocument.Parse(await missingRoom.Content.ReadAsStringAsync());
        hiddenProblem.RootElement.GetProperty("code").GetString().ShouldBe(missingProblem.RootElement.GetProperty("code").GetString());
        using var invalidFilters = await GetAsync(managerToken, "/api/v1/rooms?status=unknown&pageSize=101");
        invalidFilters.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var secondBuildingResponse = await SendJsonAsync(managerToken, HttpMethod.Post, $"{root}/buildings", new { Code = "B2", Name = "Second" });
        using (secondBuildingResponse)
        {
            secondBuildingResponse.StatusCode.ShouldBe(HttpStatusCode.Created);
            var secondBuilding = (await secondBuildingResponse.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.HierarchyDto>())!;
            using var sameFloorCodeOtherBuilding = await SendJsonAsync(managerToken, HttpMethod.Post, $"{root}/buildings/{secondBuilding.Id:D}/floors", new { Code = "F1", Name = "Other branch first floor" });
            sameFloorCodeOtherBuilding.StatusCode.ShouldBe(HttpStatusCode.Created);
            var branchFloor = (await sameFloorCodeOtherBuilding.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.HierarchyDto>())!;
            using var crossBuildingDuplicateRoom = await SendJsonAsync(managerToken, HttpMethod.Post, "/api/v1/rooms", roomPayload with { BuildingId = secondBuilding.Id });
            crossBuildingDuplicateRoom.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            using var dbScope = FunctionalTestSetup.ScopeFactory.CreateScope();
            var db = dbScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Rooms.Add(BHMS_Backend.Domain.Properties.Room.Create(property.Id, "DB-BRANCH", "Studio", null, 0, 1,
                buildingId: secondBuilding.Id, floorId: floor.Id));
            await Should.ThrowAsync<DbUpdateException>(() => db.SaveChangesAsync());
            using var crossPropertyScope = FunctionalTestSetup.ScopeFactory.CreateScope();
            var crossPropertyDb = crossPropertyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            crossPropertyDb.Rooms.Add(BHMS_Backend.Domain.Properties.Room.Create(outside.Id, "DB-PROPERTY", "Studio", null, 0, 1,
                buildingId: building.Id));
            await Should.ThrowAsync<DbUpdateException>(() => crossPropertyDb.SaveChangesAsync());
        }
        using (var verifyRooms = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var persistedRooms = verifyRooms.ServiceProvider.GetRequiredService<ApplicationDbContext>().Rooms;
            (await persistedRooms.CountAsync()).ShouldBe(4);
            (await persistedRooms.CountAsync(x => x.PropertyId == property.Id)).ShouldBe(3);
        }
        using (var auditScope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var roomAudits = await auditScope.ServiceProvider.GetRequiredService<ApplicationDbContext>().AuditEvents
                .Where(x => x.Action == "property.room.create" && x.Outcome == "Succeeded"
                    && x.PropertyId == property.Id).ToListAsync();
            roomAudits.Count.ShouldBe(3);
            roomAudits.All(x => x.PropertyId == property.Id && x.ResourceType == "Room").ShouldBeTrue();
        }
        using var propertyBlocked = await PostLifecycleAsync(owner.Token, property.Id, "deactivate", property.Version, "Has active hierarchy");
        propertyBlocked.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        using var list = await GetAsync(managerToken, $"{root}/buildings/{building.Id:D}/floors");
        list.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await list.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.HierarchyDto[]>())!.Single().Id.ShouldBe(floor.Id);
        using var update = await SendJsonAsync(managerToken, HttpMethod.Put, $"{root}/buildings/{building.Id:D}/floors/{floor.Id:D}", new { Name = " First Updated ", Version = floor.Version });
        update.StatusCode.ShouldBe(HttpStatusCode.OK, await update.Content.ReadAsStringAsync());
        floor = (await update.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.HierarchyDto>())!;
        using var staleUpdate = await SendJsonAsync(managerToken, HttpMethod.Put, $"{root}/buildings/{building.Id:D}/floors/{floor.Id:D}", new { Name = "Stale value", Version = originalFloorVersion });
        staleUpdate.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        using var blockedBuilding = await SendJsonAsync(managerToken, HttpMethod.Post, $"{root}/buildings/{building.Id:D}/deactivate", new { Version = building.Version, Reason = "Has active floor" });
        blockedBuilding.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        using var inactiveFloorResponse = await SendJsonAsync(managerToken, HttpMethod.Post, $"{root}/buildings/{building.Id:D}/floors/{floor.Id:D}/deactivate", new { Version = floor.Version, Reason = "Floor closure" });
        inactiveFloorResponse.StatusCode.ShouldBe(HttpStatusCode.OK, await inactiveFloorResponse.Content.ReadAsStringAsync());
        var inactiveFloor = (await inactiveFloorResponse.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.HierarchyDto>())!;
        using var inactiveBuildingResponse = await SendJsonAsync(managerToken, HttpMethod.Post, $"{root}/buildings/{building.Id:D}/deactivate", new { Version = building.Version, Reason = "Building closure" });
        inactiveBuildingResponse.StatusCode.ShouldBe(HttpStatusCode.OK, await inactiveBuildingResponse.Content.ReadAsStringAsync());
        using var inactiveAncestorRoom = await SendJsonAsync(managerToken, HttpMethod.Post, "/api/v1/rooms", roomPayload with { Code = "ROOM-07", BuildingId = building.Id });
        inactiveAncestorRoom.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var inactiveBuilding = (await inactiveBuildingResponse.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.HierarchyDto>())!;
        using var blockedFloorReactivate = await SendJsonAsync(managerToken, HttpMethod.Post, $"{root}/buildings/{building.Id:D}/floors/{floor.Id:D}/reactivate", new { Version = inactiveFloor.Version, Reason = "Parent inactive" });
        blockedFloorReactivate.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        using var readBuilding = await GetAsync(managerToken, $"{root}/buildings/{building.Id:D}");
        readBuilding.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await readBuilding.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.HierarchyDto>())!.Status.ShouldBe("inactive");
        using var outOfScope = await GetAsync(managerToken, $"/api/v1/properties/{outside.Id:D}/buildings/{building.Id:D}");
        outOfScope.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        inactiveBuilding.Status.ShouldBe("inactive");
    }

    [Test]
    public async Task ListAndDetailApplyAuthoritativeScopeBeforeFiltersAndCounts()
    {
        var ownerId = await CreateUserAsync("read-owner@local", Roles.Owner);
        var managerId = await CreateUserAsync("read-manager@local", Roles.Manager);
        var cashierId = await CreateUserAsync("read-cashier@local", Roles.CashierAccountant);
        var alpha = await AddPropertyAsync("ALPHA", "Alpha House");
        var beta = await AddPropertyAsync("BETA", "Beta House");
        var gamma = await AddPropertyAsync("GAMMA", "Gamma House");
        await AssignScopesAsync(ownerId, managerId, [alpha.Id, beta.Id]);
        await AssignScopesAsync(ownerId, cashierId, [beta.Id]);
        await SetInactiveAsync(beta.Id);
        var managerToken = await LoginAsync("read-manager@local");
        var cashierToken = await LoginAsync("read-cashier@local");

        using var managerList = await GetAsync(managerToken, "/api/v1/properties?search=house&page=1&pageSize=1");
        var managerPage = await managerList.Content.ReadFromJsonAsync<PropertyPage>();
        managerList.StatusCode.ShouldBe(HttpStatusCode.OK);
        managerPage!.TotalCount.ShouldBe(2);
        managerPage.Items.Count.ShouldBe(1);
        managerPage.Items[0].Code.ShouldBe("ALPHA");
        managerPage.Page.ShouldBe(1);
        managerPage.PageSize.ShouldBe(1);

        using var outsideSearch = await GetAsync(managerToken, "/api/v1/properties?search=gamma");
        var emptyPage = await outsideSearch.Content.ReadFromJsonAsync<PropertyPage>();
        emptyPage!.TotalCount.ShouldBe(0);
        emptyPage.Items.ShouldBeEmpty();

        using var cashierRead = await GetAsync(cashierToken, $"/api/v1/properties/{beta.Id:D}");
        var betaDetail = await cashierRead.Content.ReadFromJsonAsync<PropertyDto>();
        cashierRead.StatusCode.ShouldBe(HttpStatusCode.OK);
        betaDetail!.Status.ShouldBe("inactive");
        using var activeOnly = await GetAsync(managerToken, "/api/v1/properties?status=active");
        (await activeOnly.Content.ReadFromJsonAsync<PropertyPage>())!.TotalCount.ShouldBe(1);
        using var invalidPage = await GetAsync(managerToken, "/api/v1/properties?page=0&pageSize=101");
        invalidPage.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        using var outsideDetail = await GetAsync(managerToken, $"/api/v1/properties/{gamma.Id:D}");
        using var missingDetail = await GetAsync(managerToken, $"/api/v1/properties/{Guid.CreateVersion7():D}");
        outsideDetail.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        missingDetail.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var outsideProblem = JsonDocument.Parse(await outsideDetail.Content.ReadAsStringAsync());
        using var missingProblem = JsonDocument.Parse(await missingDetail.Content.ReadAsStringAsync());
        outsideProblem.RootElement.GetProperty("code").GetString()
            .ShouldBe(missingProblem.RootElement.GetProperty("code").GetString());

        var owner = await CreateUserAndTokenAsync("read-global-owner@local", Roles.Owner);
        using var ownerList = await GetAsync(owner.Token, "/api/v1/properties?search=house");
        (await ownerList.Content.ReadFromJsonAsync<PropertyPage>())!.TotalCount.ShouldBe(3);
    }

    [Test]
    public async Task ManagerCanUpdateInScopeAndStaleVersionCannotOverwriteLatestValues()
    {
        var ownerId = await CreateUserAsync("update-owner@local", Roles.Owner);
        var managerId = await CreateUserAsync("update-manager@local", Roles.Manager);
        var cashierId = await CreateUserAsync("update-cashier@local", Roles.CashierAccountant);
        var property = await AddPropertyAsync("IMMUTABLE-1", "Original");
        var outside = await AddPropertyAsync("IMMUTABLE-2", "Outside");
        await AssignScopesAsync(ownerId, managerId, [property.Id]);
        await AssignScopesAsync(ownerId, cashierId, [property.Id]);
        var managerToken = await LoginAsync("update-manager@local");
        var cashierToken = await LoginAsync("update-cashier@local");

        using var initialResponse = await GetAsync(managerToken, $"/api/v1/properties/{property.Id:D}");
        initialResponse.StatusCode.ShouldBe(HttpStatusCode.OK, await initialResponse.Content.ReadAsStringAsync());
        var initial = await initialResponse.Content.ReadFromJsonAsync<PropertyDto>();
        initial.ShouldNotBeNull();
        using var firstUpdate = await PutAsync(managerToken, property.Id, new
        {
            Name = "Updated",
            Address = "New Address",
            Description = "New Description",
            Version = initial.Version,
            Code = "ATTEMPTED-CODE-CHANGE",
        });
        var updated = await firstUpdate.Content.ReadFromJsonAsync<PropertyDto>();
        firstUpdate.StatusCode.ShouldBe(HttpStatusCode.OK);
        updated!.Name.ShouldBe("Updated");
        updated.Code.ShouldBe("IMMUTABLE-1");
        updated.Version.ShouldBeGreaterThan(initial.Version);

        using var stale = await PutAsync(managerToken, property.Id, new
        {
            Name = "Stale overwrite", Address = (string?)null,
            Description = (string?)null, Version = initial.Version,
        });
        using var staleProblem = JsonDocument.Parse(await stale.Content.ReadAsStringAsync());
        stale.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        staleProblem.RootElement.GetProperty("code").GetString().ShouldBe("concurrency_conflict");
        staleProblem.RootElement.GetProperty("currentVersion").GetString()
            .ShouldBe(updated.Version.ToString(System.Globalization.CultureInfo.InvariantCulture));

        using var readAfterStale = await GetAsync(managerToken, $"/api/v1/properties/{property.Id:D}");
        (await readAfterStale.Content.ReadFromJsonAsync<PropertyDto>())!.Name.ShouldBe("Updated");

        using var outsideUpdate = await PutAsync(managerToken, outside.Id, new
        {
            Name = "Leak", Address = (string?)null, Description = (string?)null, Version = 1u,
        });
        outsideUpdate.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var cashierUpdate = await PutAsync(cashierToken, property.Id, new
        {
            Name = "Cashier edit", Address = (string?)null, Description = (string?)null, Version = updated.Version,
        });
        cashierUpdate.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var missingVersion = await PutAsync(managerToken, property.Id, new
        {
            Name = "Missing version", Address = (string?)null, Description = (string?)null,
        });
        missingVersion.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var invalidFields = await PutAsync(managerToken, property.Id, new
        {
            Name = "   ", Address = (string?)null, Description = (string?)null, Version = updated.Version,
        });
        invalidFields.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var propertyAudits = await verify.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .AuditEvents.Where(item => item.Action == "property.update")
            .ToListAsync();
        propertyAudits.Count(item => item.Outcome == "Succeeded").ShouldBe(1);
        propertyAudits.Single(item => item.Outcome == "Succeeded").PropertyId.ShouldBe(property.Id);
        propertyAudits.Count(item => item.Outcome == "Denied").ShouldBe(2,
            string.Join(",", propertyAudits.Select(item => $"{item.Outcome}:{item.ReasonCode}")));
    }

    [Test]
    public async Task LifecycleRequiresGlobalScopeReasonAndCurrentVersion()
    {
        var owner = await CreateUserAndTokenAsync("lifecycle-owner@local", Roles.Owner);
        var creatorId = await CreatePropertyCreatorAsync("lifecycle-creator@local");
        var property = await AddPropertyAsync("LIFE-1", "Lifecycle House");
        var ownerId = owner.UserId;
        await AssignScopesAsync(ownerId, creatorId, [property.Id]);
        var creatorToken = await LoginAsync("lifecycle-creator@local");

        using var managerAttempt = await PostLifecycleAsync(creatorToken, property.Id, "deactivate", property.Version, "stop");
        managerAttempt.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        using var missingReason = await PostLifecycleAsync(owner.Token, property.Id, "deactivate", property.Version, " ");
        missingReason.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var oversizedReason = await PostLifecycleAsync(owner.Token, property.Id, "deactivate",
            property.Version, new string('R', 501));
        oversizedReason.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        using var deactivate = await PostLifecycleAsync(owner.Token, property.Id, "deactivate", property.Version, "Closing this location");
        var inactive = await deactivate.Content.ReadFromJsonAsync<PropertyDto>();
        deactivate.StatusCode.ShouldBe(HttpStatusCode.OK);
        inactive!.Status.ShouldBe("inactive");
        inactive.Version.ShouldBeGreaterThan(property.Version);

        using var staleReactivate = await PostLifecycleAsync(owner.Token, property.Id,
            "reactivate", property.Version, "Stale reactivation");
        using var staleProblem = JsonDocument.Parse(await staleReactivate.Content.ReadAsStringAsync());
        staleReactivate.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        staleProblem.RootElement.GetProperty("code").GetString().ShouldBe("concurrency_conflict");
        staleProblem.RootElement.GetProperty("currentVersion").GetString()
            .ShouldBe(inactive.Version.ToString(System.Globalization.CultureInfo.InvariantCulture));

        using var reactivate = await PostLifecycleAsync(owner.Token, property.Id, "reactivate", inactive.Version, "Reopening location");
        var active = await reactivate.Content.ReadFromJsonAsync<PropertyDto>();
        reactivate.StatusCode.ShouldBe(HttpStatusCode.OK);
        active!.Status.ShouldBe("active");

        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var auditRows = await verify.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .AuditEvents.Where(item => item.ResourceId == property.Id
                && (item.Action == "property.deactivate" || item.Action == "property.reactivate"))
            .OrderBy(item => item.OccurredAtUtc).ToListAsync();
        auditRows.Any(item => item.Action == "property.deactivate" && item.Outcome == "Succeeded"
            && item.ChangesJson.Contains("Closing this location", StringComparison.Ordinal)).ShouldBeTrue();
        auditRows.Any(item => item.Action == "property.reactivate" && item.Outcome == "Succeeded"
            && item.ChangesJson.Contains("Reopening location", StringComparison.Ordinal)).ShouldBeTrue();
        auditRows.Where(item => item.Outcome == "Succeeded").All(item => item.PropertyId == property.Id
            && item.ChangesJson.Contains("LIFE-1", StringComparison.Ordinal)).ShouldBeTrue();
        auditRows.Any(item => item.Action == "property.deactivate" && item.Outcome == "Denied"
            && item.ReasonCode == "access.global_property_scope_required" && item.ChangesJson == "[]").ShouldBeTrue();
    }

    [Test]
    public async Task ActiveDescendantGuardDeniesLifecycleAndWritesOnlyDeniedAudit()
    {
        await TestApp.RunAsOwnerAsync();
        var property = await AddPropertyAsync("DESC-1", "Guarded House");
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var services = scope.ServiceProvider;
            var service = new PropertyLifecycleService(
                services.GetRequiredService<IApplicationDbContext>(),
                services.GetRequiredService<IUser>(),
                services.GetRequiredService<IAccessService>(),
                services.GetRequiredService<IPropertyScopeResolver>(),
                new ActiveDescendantChecker(),
                services.GetRequiredService<IPropertyVersionReader>(),
                services.GetRequiredService<IDatabaseExceptionClassifier>(),
                services.GetRequiredService<IAuditService>());

            await Should.ThrowAsync<ConflictException>(() => service.HandleAsync(
                new DeactivatePropertyCommand(property.Id, property.Version, "Blocked by child"),
                CancellationToken.None));
        }

        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await context.Properties.AsNoTracking().SingleAsync(item => item.Id == property.Id))
            .Status.ShouldBe(PropertyStatus.Active);
        var audit = await context.AuditEvents.SingleAsync(item => item.ResourceId == property.Id);
        audit.Outcome.ShouldBe("Denied");
        audit.ReasonCode.ShouldBe("property.active_descendants");
        audit.ChangesJson.ShouldBe("[]");
    }

    [Test]
    public async Task RoomUpdateAndLifecycleProtectScopeVersionAndHierarchy()
    {
        var owner = await CreateUserAndTokenAsync("room-management-owner@local", Roles.Owner);
        var managerId = await CreateUserAsync("room-management-manager@local", Roles.Manager);
        var property = await AddPropertyAsync("RM-1", "Room Management House");
        var outside = await AddPropertyAsync("RM-2", "Other House");
        await AssignScopesAsync(owner.UserId, managerId, [property.Id]);
        var manager = await LoginAsync("room-management-manager@local");
        var root = $"/api/v1/properties/{property.Id:D}";
        using var buildingResponse = await SendJsonAsync(manager, HttpMethod.Post, $"{root}/buildings", new { Code = "B1", Name = "Main" });
        var building = (await buildingResponse.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.HierarchyDto>())!;
        using var floorResponse = await SendJsonAsync(manager, HttpMethod.Post, $"{root}/buildings/{building.Id:D}/floors", new { Code = "F1", Name = "First" });
        var floor = (await floorResponse.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.HierarchyDto>())!;
        using var roomResponse = await SendJsonAsync(manager, HttpMethod.Post, "/api/v1/rooms", new
        {
            PropertyId = property.Id, BuildingId = building.Id, FloorId = floor.Id,
            Code = "201", TypeLabel = "Studio", Area = (decimal?)null,
            CurrentRentAmount = 1_000_000L, Currency = "VND", Capacity = 1, Status = "available",
        });
        roomResponse.StatusCode.ShouldBe(HttpStatusCode.Created);
        var room = (await roomResponse.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.RoomDto>())!;
        var originalRoomVersion = room.Version;

        using var update = await SendJsonAsync(manager, HttpMethod.Put, $"/api/v1/rooms/{room.Id:D}", new
        {
            TypeLabel = "Premium Studio", Area = 28.50m, CurrentRentAmount = 2_000_000L,
            Capacity = 3, BuildingId = building.Id, FloorId = floor.Id, Version = room.Version,
            Code = "CHANGED", CurrentOccupantCount = 999, Status = "occupied",
        });
        update.StatusCode.ShouldBe(HttpStatusCode.OK, await update.Content.ReadAsStringAsync());
        room = (await update.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.RoomDto>())!;
        room.Code.ShouldBe("201");
        room.Status.ShouldBe("available");
        room.TypeLabel.ShouldBe("Premium Studio");
        room.Area.ShouldBe(28.50m);
        room.CurrentRentAmount.ShouldBe(2_000_000L);
        room.Capacity.ShouldBe(3);
        var updatedVersion = room.Version;

        using var staleUpdate = await SendJsonAsync(manager, HttpMethod.Put, $"/api/v1/rooms/{room.Id:D}", new
        {
            TypeLabel = "Lost update", Area = room.Area, CurrentRentAmount = 1L,
            Capacity = 1, BuildingId = building.Id, FloorId = floor.Id, Version = originalRoomVersion,
        });
        staleUpdate.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        using var invalidUpdate = await SendJsonAsync(manager, HttpMethod.Put, $"/api/v1/rooms/{room.Id:D}", new
        {
            TypeLabel = "Invalid", Area = 0m, CurrentRentAmount = -1L,
            Capacity = 0, BuildingId = building.Id, FloorId = floor.Id, Version = updatedVersion,
        });
        invalidUpdate.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        using var outsideBuildingResponse = await SendJsonAsync(owner.Token, HttpMethod.Post, $"/api/v1/properties/{outside.Id:D}/buildings", new { Code = "OB1", Name = "Outside" });
        var outsideBuilding = (await outsideBuildingResponse.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.HierarchyDto>())!;
        using var crossPropertyMove = await SendJsonAsync(manager, HttpMethod.Put, $"/api/v1/rooms/{room.Id:D}", new
        {
            TypeLabel = room.TypeLabel, Area = room.Area, CurrentRentAmount = room.CurrentRentAmount,
            Capacity = room.Capacity, BuildingId = outsideBuilding.Id, FloorId = (Guid?)null, Version = updatedVersion,
        });
        crossPropertyMove.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        using var deactivate = await SendJsonAsync(manager, HttpMethod.Post, $"/api/v1/rooms/{room.Id:D}/deactivate", new { Version = updatedVersion, Reason = "Stop renting" });
        deactivate.StatusCode.ShouldBe(HttpStatusCode.OK, await deactivate.Content.ReadAsStringAsync());
        room = (await deactivate.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.RoomDto>())!;
        room.Status.ShouldBe("inactive");
        var inactiveRoomVersion = room.Version;
        using var inactiveAvailability = await GetAsync(manager, "/api/v1/rooms?availableOnly=true");
        (await inactiveAvailability.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.RoomPage>())!.Items
            .Any(item => item.Id == room.Id).ShouldBeFalse();
        using var staleReactivate = await SendJsonAsync(manager, HttpMethod.Post, $"/api/v1/rooms/{room.Id:D}/reactivate", new { Version = updatedVersion, Reason = "Stale request" });
        staleReactivate.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        using var floorOff = await SendJsonAsync(manager, HttpMethod.Post, $"{root}/buildings/{building.Id:D}/floors/{floor.Id:D}/deactivate", new { Version = floor.Version, Reason = "Close floor" });
        floorOff.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var buildingOff = await SendJsonAsync(manager, HttpMethod.Post, $"{root}/buildings/{building.Id:D}/deactivate", new { Version = building.Version, Reason = "Close building" });
        buildingOff.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var inactiveParentReactivate = await SendJsonAsync(manager, HttpMethod.Post, $"/api/v1/rooms/{room.Id:D}/reactivate", new { Version = inactiveRoomVersion, Reason = "Parent remains inactive" });
        inactiveParentReactivate.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var buildingOffDto = (await buildingOff.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.HierarchyDto>())!;
        using var buildingOn = await SendJsonAsync(manager, HttpMethod.Post, $"{root}/buildings/{building.Id:D}/reactivate", new { Version = buildingOffDto.Version, Reason = "Reopen building" });
        buildingOn.StatusCode.ShouldBe(HttpStatusCode.OK);
        var floorOffDto = (await floorOff.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.HierarchyDto>())!;
        using var floorOn = await SendJsonAsync(manager, HttpMethod.Post, $"{root}/buildings/{building.Id:D}/floors/{floor.Id:D}/reactivate", new { Version = floorOffDto.Version, Reason = "Reopen floor" });
        floorOn.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var roomOn = await SendJsonAsync(manager, HttpMethod.Post, $"/api/v1/rooms/{room.Id:D}/reactivate", new { Version = inactiveRoomVersion, Reason = "Resume renting" });
        roomOn.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await roomOn.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.RoomDto>())!.Status.ShouldBe("available");
        using var availableRooms = await GetAsync(manager, "/api/v1/rooms?availableOnly=true");
        (await availableRooms.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.RoomPage>())!.Items
            .Any(item => item.Id == room.Id).ShouldBeTrue();

        var cashierId = await CreateUserAsync("room-management-cashier@local", Roles.CashierAccountant);
        await AssignScopesAsync(owner.UserId, cashierId, [property.Id]);
        var cashier = await LoginAsync("room-management-cashier@local");
        using var cashierRoomList = await GetAsync(cashier, "/api/v1/rooms?search=201");
        (await cashierRoomList.Content.ReadFromJsonAsync<BHMS_Backend.Application.Properties.RoomPage>())!
            .Items.Select(item => item.Id).ShouldBe([room.Id]);
        using var deniedUpdate = await SendJsonAsync(cashier, HttpMethod.Put, $"/api/v1/rooms/{room.Id:D}", new
        {
            TypeLabel = room.TypeLabel, Area = room.Area, CurrentRentAmount = room.CurrentRentAmount,
            Capacity = room.Capacity, BuildingId = building.Id, FloorId = floor.Id, Version = room.Version,
        });
        deniedUpdate.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var deniedLifecycle = await SendJsonAsync(cashier, HttpMethod.Post, $"/api/v1/rooms/{room.Id:D}/deactivate", new
        {
            Version = room.Version, Reason = "Unauthorized",
        });
        deniedLifecycle.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        using var hiddenUpdate = await SendJsonAsync(manager, HttpMethod.Put, $"/api/v1/rooms/{Guid.CreateVersion7():D}", new
        {
            TypeLabel = "Hidden", Area = (decimal?)null, CurrentRentAmount = 0L,
            Capacity = 1, BuildingId = (Guid?)null, FloorId = (Guid?)null, Version = 1u,
        });
        hiddenUpdate.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var auditsScope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var audits = await auditsScope.ServiceProvider.GetRequiredService<ApplicationDbContext>().AuditEvents
            .Where(x => x.ResourceId == room.Id && x.PropertyId == property.Id).ToListAsync();
        audits.Any(x => x.Action == "property.room.update" && x.Outcome == "Succeeded" && x.ChangesJson.Contains("CurrentRentAmount", StringComparison.Ordinal)).ShouldBeTrue();
        audits.Any(x => x.Action == "property.room.deactivate" && x.Outcome == "Succeeded" && x.ChangesJson.Contains("Stop renting", StringComparison.Ordinal)).ShouldBeTrue();
        audits.Any(x => x.Action == "property.room.reactivate" && x.Outcome == "Succeeded" && x.ChangesJson.Contains("Resume renting", StringComparison.Ordinal)).ShouldBeTrue();
        var deniedRoomAudits = await auditsScope.ServiceProvider.GetRequiredService<ApplicationDbContext>().AuditEvents
            .Where(item => item.ResourceId == room.Id && item.Outcome == "Denied").ToListAsync();
        deniedRoomAudits.Count.ShouldBeGreaterThanOrEqualTo(4);
        deniedRoomAudits.All(item => item.PropertyId is null && item.ChangesJson == "[]").ShouldBeTrue();
    }

    private static async Task<(Guid UserId, string Token)> CreateUserAndTokenAsync(string email, string role)
    {
        var userId = await CreateUserAsync(email, role);
        var session = await LoginAsync(email);
        return (userId, session);
    }

    private static async Task<string> LoginAsync(string email)
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        var user = await services.GetRequiredService<UserManager<ApplicationUser>>().FindByEmailAsync(email);
        user.ShouldNotBeNull();
        var principal = await services.GetRequiredService<SignInManager<ApplicationUser>>()
            .CreateUserPrincipalAsync(user);
        var options = services.GetRequiredService<IOptionsMonitor<BearerTokenOptions>>()
            .Get(IdentityConstants.BearerScheme);
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        var ticket = new AuthenticationTicket(principal, new AuthenticationProperties
        {
            IssuedUtc = now,
            ExpiresUtc = now.Add(options.BearerTokenExpiration),
        }, IdentityConstants.BearerScheme);
        return options.BearerTokenProtector.Protect(ticket);
    }

    private static async Task<Guid> CreateUserAsync(string email, string role)
    {
        return await TestApp.RunAsUserAsync(email, Password, [role]);
    }

    private sealed class RejectingRoomAuditService : IAuditService
    {
        public void StageSucceeded(AuditEventDraft auditEvent) =>
            throw new InvalidOperationException("Injected audit failure.");

        public Task WriteDeniedAsync(AuditEventDraft auditEvent, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Injected audit failure.");
    }

    private sealed class FixedRoomUser(Guid userId) : IUser
    {
        public Guid? Id => userId;
    }

    private sealed class BlockingRoomAuditService(IAuditService inner) : IAuditService
    {
        public TaskCompletionSource Staged { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void StageSucceeded(AuditEventDraft auditEvent)
        {
            Staged.TrySetResult();
            Release.Task.GetAwaiter().GetResult();
            inner.StageSucceeded(auditEvent);
        }

        public Task WriteDeniedAsync(AuditEventDraft auditEvent, CancellationToken cancellationToken = default) =>
            inner.WriteDeniedAsync(auditEvent, cancellationToken);
    }

    private static async Task<Guid> CreatePropertyCreatorAsync(string email)
    {
        var userId = await TestApp.RunAsUserAsync(email, Password, []);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var role = new ApplicationRole { Name = "PropertyCreator", IsActive = true };
        (await scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>().CreateAsync(role))
            .Succeeded.ShouldBeTrue();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        context.RolePermissions.Add(new RolePermission
        {
            RoleId = role.Id,
            PermissionKey = BHMS_Backend.Application.Common.Security.Capabilities.PropertyCreate,
            IsActive = true,
        });
        await context.SaveChangesAsync();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByIdAsync(userId.ToString("D"));
        (await userManager.AddToRoleAsync(user!, role.Name!)).Succeeded.ShouldBeTrue();
        return userId;
    }

    private static async Task<Property> AddPropertyAsync(string code, string name)
    {
        var property = Property.Create(code, name);
        await TestApp.AddAsync(property);
        return property;
    }

    private static async Task AssignScopesAsync(Guid ownerId, Guid targetId, Guid[] ids)
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        (await scope.ServiceProvider.GetRequiredService<IAccessService>()
            .SetUserPropertyScopesAsync(ownerId, targetId, ids)).Succeeded.ShouldBeTrue();
    }

    private static async Task SetInactiveAsync(Guid id)
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var property = await context.Properties.SingleAsync(candidate => candidate.Id == id);
        property.Deactivate().ShouldBeTrue();
        await context.SaveChangesAsync();
    }

    private static Task<HttpResponseMessage> GetAsync(string token, string path)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return FunctionalTestSetup.Client.SendAsync(request);
    }

    private static Task<HttpResponseMessage> SendJsonAsync(string token, HttpMethod method, string path, object body)
    {
        var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return FunctionalTestSetup.Client.SendAsync(request);
    }

    private static Task<HttpResponseMessage> PutAsync(string token, Guid id, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/properties/{id:D}")
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return FunctionalTestSetup.Client.SendAsync(request);
    }

    private static Task<HttpResponseMessage> PostLifecycleAsync(string token, Guid id, string action, uint version, string reason)
    {
        return SendLifecycleAsync(token, id, action, new { Version = version, Reason = reason });
    }

    private static Task<HttpResponseMessage> SendLifecycleAsync(string token, Guid id, string action, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/properties/{id:D}/{action}")
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return FunctionalTestSetup.Client.SendAsync(request);
    }

    private sealed class ActiveDescendantChecker : IPropertyDescendantChecker
    {
        public Task<bool> HasActiveDescendantsAsync(Guid propertyId, CancellationToken cancellationToken = default) =>
            Task.FromResult(true);
    }
}
