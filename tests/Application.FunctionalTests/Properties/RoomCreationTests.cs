using System.Net;
using System.Text.Json;
using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Properties.Rooms.Commands.CreateRoom;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Web.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Application.FunctionalTests.Properties;

public sealed class RoomCreationTests : TestBase
{
    [TestCase(0, "available")]
    [TestCase(2, "available")]
    [TestCase(0, "inactive")]
    [TestCase(2, "inactive")]
    public async Task ScopedManagerShouldCreateRoomWithAuthoritativeBranchAndOneAudit(
        int depth,
        string status
    )
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("ROOM-CREATE");
        Building? building =
            depth > 0 ? await HierarchyTestSupport.AddBuildingAsync(property, "B") : null;
        Floor? floor = null;
        if (depth == 2)
        {
            floor = Floor.Create(property.Id, building!.Id, "F", "Floor");
            await TestApp.AddAsync(floor);
        }
        var manager = await TestApp.RunAsUserAsync(
            "room-manager@local",
            "Testing1234!",
            [Roles.Manager]
        );
        await HierarchyTestSupport.AssignAsync(owner, manager, property, Roles.Manager);
        var body = Body(property.Id, building?.Id, floor?.Id);
        body["status"] = status;
        body["currentRentalAmount"] = long.MaxValue;
        body["area"] = Room.MaximumArea;
        using var response = await CreateAsync(
            await HierarchyTestSupport.TokenAsync(manager),
            body
        );
        var result = await HierarchyTestSupport.ReadAsync<RoomResponse>(
            response,
            HttpStatusCode.Created
        );
        result.PropertyId.ShouldBe(property.Id);
        result.BuildingId.ShouldBe(building?.Id);
        result.FloorId.ShouldBe(floor?.Id);
        result.Code.ShouldBe("p-101");
        result.TypeLabel.ShouldBe("Studio");
        result.Status.ShouldBe(status);
        result.CurrentRentalAmount.ShouldBe(long.MaxValue);
        result.Area.ShouldBe(Room.MaximumArea);
        result.Capacity.ShouldBe(2);
        result.Version.ShouldBeGreaterThan(0u);
        response
            .Headers.Location!.ToString()
            .ShouldBe($"/api/v1/properties/{property.Id:D}/rooms/{result.Id:D}");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var room = await context.Rooms.AsNoTracking().SingleAsync();
        room.Version.ShouldBe(result.Version);
        room.NormalizedCode.ShouldBe("P-101");
        var audit = await context.AuditEvents.SingleAsync(item =>
            item.Action == AuditAction.CreateRoom
        );
        audit.ResourceId.ShouldBe(result.Id);
        audit.ResourceType.ShouldBe(AuditResourceType.Room);
        audit.PropertyId.ShouldBe(property.Id);
        audit.Outcome.ShouldBe(AuditOutcome.Succeeded);
        using var changes = JsonDocument.Parse(audit.ChangesJson);
        changes.RootElement.GetArrayLength().ShouldBe(2);
        audit.ChangesJson.ShouldNotContain("CurrentRentalAmount");
    }

    [Test]
    public async Task OptionalLocationAndAreaShouldRemainNullAndZeroRentShouldBeAccepted()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("ROOM-NULL");
        var body = Body(property.Id);
        body.Remove("buildingId");
        body.Remove("floorId");
        body.Remove("area");
        body["currentRentalAmount"] = 0;
        using var response = await CreateAsync(await HierarchyTestSupport.TokenAsync(owner), body);
        var room = await HierarchyTestSupport.ReadAsync<RoomResponse>(
            response,
            HttpStatusCode.Created
        );
        room.Area.ShouldBeNull();
        room.BuildingId.ShouldBeNull();
        room.FloorId.ShouldBeNull();
        room.CurrentRentalAmount.ShouldBe(0);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        json.RootElement.EnumerateObject()
            .Select(item => item.Name)
            .ShouldBe(
                [
                    "id",
                    "propertyId",
                    "buildingId",
                    "floorId",
                    "code",
                    "typeLabel",
                    "area",
                    "currentRentalAmount",
                    "capacity",
                    "status",
                    "version",
                ],
                ignoreOrder: true
            );
    }

    [Test]
    public async Task RepeatedDevelopmentSeedShouldPreserveIndependentAndFloorRooms()
    {
        await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("ROOM-SEED");
        var building = await HierarchyTestSupport.AddBuildingAsync(property, "B");
        var floor = Floor.Create(property.Id, building.Id, "F", "Floor");
        await TestApp.AddAsync(floor);
        var independent = await RoomMutationTests.AddRoomAsync(property.Id, code: "DIRECT");
        var nested = await RoomMutationTests.AddRoomAsync(
            property.Id,
            building.Id,
            floor.Id,
            "FLOOR"
        );
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var initialiser =
                scope.ServiceProvider.GetRequiredService<ApplicationDbContextInitialiser>();
            await initialiser.TrySeedAsync();
            await initialiser.TrySeedAsync();
        }
        using var restarted = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = restarted.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await db.Rooms.CountAsync()).ShouldBe(2);
        var direct = await db.Rooms.SingleAsync(room => room.Id == independent.Id);
        direct.BuildingId.ShouldBeNull();
        direct.FloorId.ShouldBeNull();
        direct.Version.ShouldBe(independent.Version);
        var assigned = await db.Rooms.SingleAsync(room => room.Id == nested.Id);
        assigned.BuildingId.ShouldBe(building.Id);
        assigned.FloorId.ShouldBe(floor.Id);
        assigned.Version.ShouldBe(nested.Version);
    }

    [Test]
    public async Task DuplicateCodesShouldConflictAcrossBuildingsButNotAcrossProperties()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var first = await HierarchyTestSupport.AddPropertyAsync("ROOM-DUP1");
        var other = await HierarchyTestSupport.AddPropertyAsync("ROOM-DUP2");
        var firstBuilding = await HierarchyTestSupport.AddBuildingAsync(first, "B1");
        var secondBuilding = await HierarchyTestSupport.AddBuildingAsync(first, "B2");
        var firstFloor = Floor.Create(first.Id, firstBuilding.Id, "F", "Floor");
        var secondFloor = Floor.Create(first.Id, secondBuilding.Id, "F", "Floor");
        await TestApp.AddAsync(firstFloor);
        await TestApp.AddAsync(secondFloor);
        var token = await HierarchyTestSupport.TokenAsync(owner);
        using var created = await CreateAsync(
            token,
            Body(first.Id, firstBuilding.Id, firstFloor.Id)
        );
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var body = Body(first.Id, secondBuilding.Id, secondFloor.Id);
        body["code"] = "P-101";
        using var duplicate = await CreateAsync(token, body);
        await BuildingHierarchyTests.AssertProblemAsync(
            duplicate,
            HttpStatusCode.Conflict,
            "duplicate_resource"
        );
        using var outside = await CreateAsync(token, Body(other.Id));
        outside.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await db.Rooms.CountAsync()).ShouldBe(2);
        var denied = await db.AuditEvents.SingleAsync(item =>
            item.Action == AuditAction.CreateRoom && item.Outcome == AuditOutcome.Denied
        );
        denied.ReasonCode.ShouldBe(AuditReasonCode.RoomDuplicateCode);
        denied.ChangesJson.ShouldBe("[]");
        denied.BusinessReason.ShouldBeNull();
        denied.PropertyId.ShouldBe(first.Id);
    }

    [TestCase("floor_without_building")]
    [TestCase("building_without_floor")]
    [TestCase("cross_property_building")]
    [TestCase("cross_building_floor")]
    [TestCase("cross_property_floor")]
    [TestCase("missing_building")]
    [TestCase("missing_floor")]
    [TestCase("missing_property")]
    public async Task InvalidBranchesShouldNotCreateOrDiscloseHierarchy(string scenario)
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("ROOM-BRANCH");
        var other = await HierarchyTestSupport.AddPropertyAsync("ROOM-OTHER");
        var building = await HierarchyTestSupport.AddBuildingAsync(property, "B1");
        var sibling = await HierarchyTestSupport.AddBuildingAsync(property, "B2");
        var outside = await HierarchyTestSupport.AddBuildingAsync(other, "B");
        var selectedFloor = Floor.Create(property.Id, building.Id, "F", "Floor");
        var floor = Floor.Create(property.Id, sibling.Id, "F", "Floor");
        var outsideFloor = Floor.Create(other.Id, outside.Id, "F", "Floor");
        await TestApp.AddAsync(floor);
        await TestApp.AddAsync(selectedFloor);
        await TestApp.AddAsync(outsideFloor);
        var body = Body(property.Id, building.Id, selectedFloor.Id);
        switch (scenario)
        {
            case "floor_without_building":
                body["buildingId"] = null;
                body["floorId"] = floor.Id;
                break;
            case "building_without_floor":
                body["floorId"] = null;
                break;
            case "cross_property_building":
                body["buildingId"] = outside.Id;
                break;
            case "cross_building_floor":
                body["floorId"] = floor.Id;
                break;
            case "cross_property_floor":
                body["floorId"] = outsideFloor.Id;
                break;
            case "missing_building":
                body["buildingId"] = Guid.NewGuid();
                break;
            case "missing_floor":
                body["floorId"] = Guid.NewGuid();
                break;
            case "missing_property":
                body["propertyId"] = Guid.NewGuid();
                break;
        }
        using var response = await CreateAsync(await HierarchyTestSupport.TokenAsync(owner), body);
        var fieldError = scenario is "floor_without_building" or "building_without_floor";
        await BuildingHierarchyTests.AssertProblemAsync(
            response,
            fieldError ? HttpStatusCode.BadRequest : HttpStatusCode.NotFound,
            fieldError ? "validation_failed" : "resource_not_found"
        );
        if (fieldError)
        {
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            json.RootElement.GetProperty("errors").TryGetProperty("FloorId", out _).ShouldBeTrue();
        }
        await AssertNoRoomsOrSuccessAsync();
    }

    [TestCase("property", "available")]
    [TestCase("building", "available")]
    [TestCase("floor", "available")]
    [TestCase("property", "inactive")]
    [TestCase("building", "inactive")]
    [TestCase("floor", "inactive")]
    public async Task AnyInactiveSelectedAncestorShouldPreventEitherInitialState(
        string ancestor,
        string status
    )
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("ROOM-PARENT");
        var building = await HierarchyTestSupport.AddBuildingAsync(property, "B");
        var floor = Floor.Create(property.Id, building.Id, "F", "Floor");
        await TestApp.AddAsync(floor);
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            if (ancestor == "property")
            {
                (await db.Properties.SingleAsync()).Deactivate();
            }
            else if (ancestor == "building")
            {
                (await db.Buildings.SingleAsync()).Deactivate();
            }
            else
            {
                (await db.Floors.SingleAsync()).Deactivate();
            }
            await db.SaveChangesAsync();
        }
        var body = Body(property.Id, building.Id, floor.Id);
        body["status"] = status;
        using var response = await CreateAsync(await HierarchyTestSupport.TokenAsync(owner), body);
        await BuildingHierarchyTests.AssertProblemAsync(
            response,
            HttpStatusCode.Conflict,
            "lifecycle_conflict"
        );
        await AssertNoRoomsOrSuccessAsync();
    }

    [TestCase("code", "")]
    [TestCase("code", "bad\ncode")]
    [TestCase("code", "limit")]
    [TestCase("typeLabel", " ")]
    [TestCase("typeLabel", "bad\ntype")]
    [TestCase("typeLabel", "limit")]
    [TestCase("capacity", "0")]
    [TestCase("currentRentalAmount", "-1")]
    [TestCase("area", "0")]
    [TestCase("area", "-1")]
    [TestCase("area", "0.001")]
    [TestCase("area", "100000000")]
    [TestCase("status", "occupied")]
    [TestCase("status", "pending_move_in")]
    [TestCase("status", "unknown")]
    [TestCase("buildingId", "empty")]
    [TestCase("floorId", "empty")]
    public async Task InvalidInputShouldReturnCorrectFieldAndMakeNoWrites(
        string field,
        string value
    )
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("ROOM-INVALID");
        var body = Body(property.Id);
        body[field] = field switch
        {
            "capacity" => int.Parse(value, System.Globalization.CultureInfo.InvariantCulture),
            "currentRentalAmount" => long.Parse(
                value,
                System.Globalization.CultureInfo.InvariantCulture
            ),
            "area" => decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture),
            "buildingId" or "floorId" => Guid.Empty,
            _ => value == "limit" ? new string('X', field == "code" ? 33 : 101) : value,
        };
        using var response = await CreateAsync(await HierarchyTestSupport.TokenAsync(owner), body);
        await BuildingHierarchyTests.AssertProblemAsync(
            response,
            HttpStatusCode.BadRequest,
            "validation_failed"
        );
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var expectedField = char.ToUpperInvariant(field[0]) + field[1..];
        json.RootElement.GetProperty("errors").TryGetProperty(expectedField, out _).ShouldBeTrue();
        await AssertNoRoomsOrSuccessAsync();
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        (
            await scope
                .ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .AuditEvents.AnyAsync(item => item.Action == AuditAction.CreateRoom)
        ).ShouldBeFalse();
    }

    [TestCase("currentRentalAmount")]
    [TestCase("status")]
    [TestCase("capacity")]
    [TestCase("code")]
    [TestCase("typeLabel")]
    public async Task MissingRequiredValuesShouldNotDefaultIntoValidData(string field)
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("ROOM-MISSING");
        var body = Body(property.Id);
        body.Remove(field);
        using var response = await CreateAsync(await HierarchyTestSupport.TokenAsync(owner), body);
        await BuildingHierarchyTests.AssertProblemAsync(
            response,
            HttpStatusCode.BadRequest,
            "validation_failed"
        );
        await AssertNoRoomsOrSuccessAsync();
    }

    [TestCase("capacity", "1.5")]
    [TestCase("capacity", "null")]
    [TestCase("currentRentalAmount", "0.5")]
    [TestCase("currentRentalAmount", "9223372036854775808")]
    [TestCase("currentRentalAmount", "null")]
    public async Task InvalidNumberShapesShouldReturnSafeBadRequest(string field, string jsonValue)
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("ROOM-NUMBER");
        var body = Body(property.Id);
        using var value = JsonDocument.Parse(jsonValue);
        body[field] = value.RootElement.Clone();
        using var response = await CreateAsync(await HierarchyTestSupport.TokenAsync(owner), body);
        await BuildingHierarchyTests.AssertProblemAsync(
            response,
            HttpStatusCode.BadRequest,
            "validation_failed"
        );
        await AssertNoRoomsOrSuccessAsync();
    }

    [Test]
    public async Task ContextualCapabilityAndScopeShouldBeRequiredBeforeValidation()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("ROOM-SCOPE");
        var outside = await HierarchyTestSupport.AddPropertyAsync("ROOM-HIDDEN");
        var cashier = await TestApp.RunAsUserAsync(
            "room-cashier@local",
            "Testing1234!",
            [Roles.CashierAccountant]
        );
        await HierarchyTestSupport.AssignAsync(owner, cashier, property, Roles.CashierAccountant);
        var invalid = Body(property.Id);
        invalid["capacity"] = 0;
        using var forbidden = await CreateAsync(
            await HierarchyTestSupport.TokenAsync(cashier),
            invalid
        );
        await BuildingHierarchyTests.AssertProblemAsync(
            forbidden,
            HttpStatusCode.Forbidden,
            "forbidden"
        );
        await HierarchyTestSupport.AssignAsync(
            owner,
            cashier,
            property,
            Roles.CashierAccountant,
            [BHMS_Backend.Application.Common.Security.Capabilities.PropertyManage]
        );
        var token = await HierarchyTestSupport.TokenAsync(cashier);
        using var hidden = await CreateAsync(token, Body(outside.Id));
        await BuildingHierarchyTests.AssertProblemAsync(
            hidden,
            HttpStatusCode.NotFound,
            "resource_not_found"
        );
        await AssertNoRoomsOrSuccessAsync();
        using var granted = await CreateAsync(token, Body(property.Id));
        granted.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task AuditOrPostSaveFailureShouldRollbackRoomAndSuccessAudit(bool afterSave)
    {
        await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("ROOM-ROLLBACK");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        IApplicationDbContext context = services.GetRequiredService<IApplicationDbContext>();
        IAuditService audit = services.GetRequiredService<IAuditService>();
        if (afterSave)
        {
            context = new HierarchyTestSupport.FailAfterSaveContext(context);
        }
        else
        {
            audit = new BuildingHierarchyTests.RejectingAuditService();
        }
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
        await Should.ThrowAsync<InvalidOperationException>(() =>
            handler.Handle(
                new CreateRoomCommand(
                    property.Id,
                    null,
                    null,
                    "FAIL",
                    "Studio",
                    null,
                    100,
                    1,
                    "available"
                ),
                CancellationToken.None
            )
        );
        await AssertNoRoomsOrSuccessAsync();
    }

    internal static Dictionary<string, object?> Body(
        Guid propertyId,
        Guid? buildingId = null,
        Guid? floorId = null
    ) =>
        new()
        {
            ["propertyId"] = propertyId,
            ["buildingId"] = buildingId,
            ["floorId"] = floorId,
            ["code"] = " p-101 ",
            ["typeLabel"] = " Studio ",
            ["area"] = null,
            ["currentRentalAmount"] = 1_000_000L,
            ["capacity"] = 2,
            ["status"] = "available",
        };

    internal static Task<HttpResponseMessage> CreateAsync(string token, object body)
    {
        var payload = JsonSerializer.SerializeToElement(
            body,
            new JsonSerializerOptions(JsonSerializerDefaults.Web)
        );
        var propertyId = payload.GetProperty("propertyId").GetGuid();
        var fields = payload
            .EnumerateObject()
            .Where(field => field.Name != "propertyId")
            .ToDictionary(field => field.Name, field => field.Value);
        return HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            $"/api/v1/properties/{propertyId}/rooms",
            fields
        );
    }

    private static async Task AssertNoRoomsOrSuccessAsync()
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await db.Rooms.AnyAsync()).ShouldBeFalse();
        (
            await db.AuditEvents.AnyAsync(item =>
                item.Action == AuditAction.CreateRoom && item.Outcome == AuditOutcome.Succeeded
            )
        ).ShouldBeFalse();
    }
}
