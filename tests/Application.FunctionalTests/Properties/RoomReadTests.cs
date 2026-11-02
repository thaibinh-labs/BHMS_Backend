using System.Net;
using System.Text.Json;
using AutoMapper;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Rooms.Queries.GetPropertyRooms;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Web.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Application.FunctionalTests.Properties;

public sealed class RoomReadTests : TestBase
{
    [TestCase(Roles.Manager)]
    [TestCase(Roles.CashierAccountant)]
    [TestCase("Custom reader")]
    public async Task CollectionAndDetailShouldApplyContextualReadCapabilityWithoutLeakingCounts(
        string roleName
    )
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var a = await HierarchyTestSupport.AddPropertyAsync("ROOM-READ-A");
        var b = await HierarchyTestSupport.AddPropertyAsync("ROOM-READ-B");
        var own = await RoomMutationTests.AddRoomAsync(a.Id);
        var hidden = await RoomMutationTests.AddRoomAsync(b.Id);
        var user = await TestApp.RunAsUserAsync("room-reader@local", "Testing1234!", []);
        if (roleName == "Custom reader")
        {
            using var setup = FunctionalTestSetup.ScopeFactory.CreateScope();
            var access = setup.ServiceProvider.GetRequiredService<IAccessService>();
            var custom = (
                await access.CreatePropertyRoleAsync(
                    owner,
                    a.Id,
                    "Custom reader",
                    [Capabilities.PropertyRead]
                )
            ).ShouldSucceed();
            (
                await access.SetUserAccessAsync(
                    owner,
                    user,
                    await access.GetAccessVersionAsync(user),
                    false,
                    [new PropertyAccessAssignment(a.Id, custom.Id, [])]
                )
            ).ShouldSucceed();
        }
        else
        {
            await HierarchyTestSupport.AssignAsync(owner, user, a, roleName);
        }
        var token = await HierarchyTestSupport.TokenAsync(user);
        using (var projectionScope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var services = projectionScope.ServiceProvider;
            (
                await new GetPropertyRoomsQueryHandler(
                    services.GetRequiredService<IApplicationDbContext>(),
                    services.GetRequiredService<IUser>(),
                    services.GetRequiredService<IPropertyScopeResolver>(),
                    services.GetRequiredService<IMapper>()
                ).Handle(new GetPropertyRoomsQuery(a.Id), CancellationToken.None)
            )
                .ShouldSucceed()
                .TotalCount.ShouldBe(1);
        }
        using var list = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Get,
            $"/api/v1/properties/{a.Id}/rooms?pageSize=1"
        );
        var page = await HierarchyTestSupport.ReadAsync<PageResponse<RoomReadResponse>>(list);
        page.TotalCount.ShouldBe(1);
        page.Items.Single().Id.ShouldBe(own.Id);
        using var detail = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Get,
            $"/api/v1/properties/{own.PropertyId}/rooms/{own.Id}"
        );
        (await HierarchyTestSupport.ReadAsync<RoomReadResponse>(detail)).PropertyCode.ShouldBe(
            a.Code.Value
        );
        foreach (var id in new[] { hidden.Id, Guid.NewGuid() })
        {
            using var missing = await HierarchyTestSupport.SendAsync(
                token,
                HttpMethod.Get,
                $"/api/v1/properties/{a.Id}/rooms/{id}"
            );
            await BuildingHierarchyTests.AssertProblemAsync(
                missing,
                HttpStatusCode.NotFound,
                "resource_not_found"
            );
            (await missing.Content.ReadAsStringAsync()).ShouldNotContain(b.Id.ToString());
        }
        foreach (var id in new[] { b.Id, Guid.NewGuid() })
        {
            using var filtered = await HierarchyTestSupport.SendAsync(
                token,
                HttpMethod.Get,
                $"/api/v1/properties/{id}/rooms"
            );
            await BuildingHierarchyTests.AssertProblemAsync(
                filtered,
                HttpStatusCode.NotFound,
                "resource_not_found"
            );
        }
        using var ownerList = await HierarchyTestSupport.SendAsync(
            await HierarchyTestSupport.TokenAsync(owner),
            HttpMethod.Get,
            $"/api/v1/properties/{b.Id}/rooms"
        );
        (
            await HierarchyTestSupport.ReadAsync<PageResponse<RoomReadResponse>>(ownerList)
        ).TotalCount.ShouldBe(1);
    }

    [Test]
    public async Task FiltersPagingAndSqlProjectionShouldPreserveLocationAvailabilityAndUnavailableExtensions()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var token = await HierarchyTestSupport.TokenAsync(owner);
        var property = await HierarchyTestSupport.AddPropertyAsync("ROOM-FILTER-A");
        var other = await HierarchyTestSupport.AddPropertyAsync("ROOM-FILTER-B");
        var building = await HierarchyTestSupport.AddBuildingAsync(property, "B");
        var floor = Floor.Create(property.Id, building.Id, "F", "Floor");
        await TestApp.AddAsync(floor);
        var direct = await RoomMutationTests.AddRoomAsync(property.Id, code: "D101");
        await RoomMutationTests.AddRoomAsync(property.Id, building.Id, floor.Id, code: "B101");
        var nested = await RoomMutationTests.AddRoomAsync(
            property.Id,
            building.Id,
            floor.Id,
            "F101"
        );
        await RoomMutationTests.AddRoomAsync(
            property.Id,
            building.Id,
            floor.Id,
            "I101",
            RoomStatus.Inactive
        );
        var pending = await RoomMutationTests.AddRoomAsync(
            property.Id,
            building.Id,
            floor.Id,
            "P101"
        );
        var occupied = await RoomMutationTests.AddRoomAsync(
            property.Id,
            building.Id,
            floor.Id,
            "O101"
        );
        await RoomMutationTests.AddRoomAsync(other.Id, code: "A101");
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var room = await db.Rooms.SingleAsync(r => r.Id == nested.Id);
            room.UpdateDetails("studio", null, Money.Create(123456789), 2, building.Id, floor.Id);
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"Rooms\" SET \"Status\" = 'pending_move_in' WHERE \"Id\" = {pending.Id}"
            );
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"Rooms\" SET \"Status\" = 'occupied' WHERE \"Id\" = {occupied.Id}"
            );
        }
        var filters = new (string Query, int Count)[]
        {
            ("", 6),
            ($"buildingId={building.Id}", 5),
            ($"floorId={floor.Id}", 5),
            ("independentOnly=false", 6),
            ("independentOnly=true", 1),
            ("independentOnly=true&availableOnly=true&search=d10", 1),
            ("independentOnly=true&status=inactive", 0),
            ("typeLabel=%20Studio%20", 5),
            ("typeLabel=studio", 1),
            ("status=occupied", 1),
            ("status=pending_move_in", 1),
            ("status=inactive", 1),
            ("availableOnly=true", 3),
            ("availableOnly=true&status=inactive", 0),
            ("search=%20d10%20", 1),
            ($"buildingId={building.Id}&floorId={floor.Id}&status=available&typeLabel=studio", 1),
            ($"buildingId={Guid.NewGuid()}", 0),
            ($"floorId={Guid.NewGuid()}", 0),
        };
        foreach (var filter in filters)
        {
            using var response = await HierarchyTestSupport.SendAsync(
                token,
                HttpMethod.Get,
                $"/api/v1/properties/{property.Id}/rooms?{filter.Query}"
            );
            var page = await HierarchyTestSupport.ReadAsync<PageResponse<RoomReadResponse>>(
                response
            );
            page.TotalCount.ShouldBe(filter.Count, filter.Query);
            page.Items.Count.ShouldBe(filter.Count);
        }
        var ids = new List<Guid>();
        var codes = new List<string>();
        for (var number = 1; number <= 3; number++)
        {
            using var response = await HierarchyTestSupport.SendAsync(
                token,
                HttpMethod.Get,
                $"/api/v1/properties/{property.Id}/rooms?page={number}&pageSize=2"
            );
            var page = await HierarchyTestSupport.ReadAsync<PageResponse<RoomReadResponse>>(
                response
            );
            page.TotalCount.ShouldBe(6);
            ids.AddRange(page.Items.Select(r => r.Id));
            codes.AddRange(page.Items.Select(r => r.Code));
        }
        ids.Distinct().Count().ShouldBe(6);
        codes.ShouldBe(["B101", "D101", "F101", "I101", "O101", "P101"]);
        using var detail = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Get,
            $"/api/v1/properties/{nested.PropertyId}/rooms/{nested.Id}"
        );
        var dto = await HierarchyTestSupport.ReadAsync<RoomReadResponse>(detail);
        dto.BuildingCode.ShouldBe("B");
        dto.FloorCode.ShouldBe("F");
        dto.CurrentRentalAmount.ShouldBe(123456789);
        dto.CurrentOccupantCount.ShouldBeNull();
        using var json = JsonDocument.Parse(await detail.Content.ReadAsStringAsync());
        foreach (var name in new[] { "occupants", "contracts", "meters" })
        {
            json.RootElement.TryGetProperty(name, out _).ShouldBeFalse();
        }
        using var directResponse = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Get,
            $"/api/v1/properties/{direct.PropertyId}/rooms/{direct.Id}"
        );
        var directDto = await HierarchyTestSupport.ReadAsync<RoomReadResponse>(directResponse);
        directDto.BuildingCode.ShouldBeNull();
        directDto.FloorCode.ShouldBeNull();
        using var queryScope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var services = queryScope.ServiceProvider;
        var context = services.GetRequiredService<ApplicationDbContext>();
        var result = await new GetPropertyRoomsQueryHandler(
            context,
            services.GetRequiredService<IUser>(),
            services.GetRequiredService<IPropertyScopeResolver>(),
            services.GetRequiredService<IMapper>()
        ).Handle(new GetPropertyRoomsQuery(property.Id), CancellationToken.None);
        result.ShouldSucceed().TotalCount.ShouldBe(6);
        context.ChangeTracker.Entries<Room>().ShouldBeEmpty();
        (await context.AuditEvents.AnyAsync(a => a.Action.StartsWith("room."))).ShouldBeFalse();
    }

    [Test]
    public async Task IndependentFilterShouldCountBeforePagingAndRespectPropertyScope()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("ROOM-INDEPENDENT");
        var outside = await HierarchyTestSupport.AddPropertyAsync("ROOM-INDEPENDENT-OUTSIDE");
        var building = await HierarchyTestSupport.AddBuildingAsync(property, "B");
        var floor = Floor.Create(property.Id, building.Id, "F", "Floor");
        await TestApp.AddAsync(floor);
        for (var index = 1; index <= 5; index++)
        {
            await RoomMutationTests.AddRoomAsync(
                property.Id,
                code: $"D{index}",
                status: index == 5 ? RoomStatus.Inactive : RoomStatus.Available
            );
        }
        await RoomMutationTests.AddRoomAsync(property.Id, building.Id, floor.Id, "A-FIRST");
        await RoomMutationTests.AddRoomAsync(property.Id, building.Id, floor.Id, "Z-LAST");
        await RoomMutationTests.AddRoomAsync(outside.Id, code: "D0");
        var manager = await TestApp.RunAsUserAsync(
            "independent-reader@local",
            "Testing1234!",
            [Roles.Manager]
        );
        await HierarchyTestSupport.AssignAsync(owner, manager, property, Roles.Manager);
        var token = await HierarchyTestSupport.TokenAsync(manager);
        var codes = new List<string>();
        for (var number = 1; number <= 4; number++)
        {
            using var response = await HierarchyTestSupport.SendAsync(
                token,
                HttpMethod.Get,
                $"/api/v1/properties/{property.Id}/rooms?independentOnly=true&page={number}&pageSize=2"
            );
            var page = await HierarchyTestSupport.ReadAsync<PageResponse<RoomReadResponse>>(
                response
            );
            page.TotalCount.ShouldBe(5);
            page.Page.ShouldBe(number);
            page.PageSize.ShouldBe(2);
            page.Items.All(room => room.BuildingId is null && room.FloorId is null).ShouldBeTrue();
            codes.AddRange(page.Items.Select(room => room.Code));
            if (number == 4)
            {
                page.Items.ShouldBeEmpty();
            }
        }
        codes.ShouldBe(["D1", "D2", "D3", "D4", "D5"]);
        using var available = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Get,
            $"/api/v1/properties/{property.Id}/rooms?independentOnly=true&availableOnly=true&typeLabel=Studio&search=d&pageSize=2"
        );
        (
            await HierarchyTestSupport.ReadAsync<PageResponse<RoomReadResponse>>(available)
        ).TotalCount.ShouldBe(4);
        using var hidden = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Get,
            $"/api/v1/properties/{outside.Id}/rooms?independentOnly=true"
        );
        await BuildingHierarchyTests.AssertProblemAsync(
            hidden,
            HttpStatusCode.NotFound,
            "resource_not_found"
        );
    }

    [TestCase("buildingId")]
    [TestCase("floorId")]
    public async Task IndependentFilterWithLocationIdShouldReturnItsFieldWithoutAudit(string field)
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("ROOM-CONTRADICTORY-FILTER");
        using var response = await HierarchyTestSupport.SendAsync(
            await HierarchyTestSupport.TokenAsync(owner),
            HttpMethod.Get,
            $"/api/v1/properties/{property.Id}/rooms?independentOnly=true&{field}={Guid.NewGuid()}"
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
            .ShouldBe(["IndependentOnly"]);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        (
            await scope
                .ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .AuditEvents.AnyAsync(a => a.Action.StartsWith("room."))
        ).ShouldBeFalse();
    }

    [TestCase("page=0")]
    [TestCase("pageSize=101")]
    [TestCase("page=2147483647&pageSize=100")]
    [TestCase("status=reserved")]
    [TestCase("buildingId=not-a-guid")]
    [TestCase("availableOnly=wrong")]
    [TestCase("independentOnly=wrong")]
    public async Task InvalidFiltersShouldReturnSafeValidationProblems(string query)
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("ROOM-INVALID-FILTERS");
        using var response = await HierarchyTestSupport.SendAsync(
            await HierarchyTestSupport.TokenAsync(owner),
            HttpMethod.Get,
            $"/api/v1/properties/{property.Id}/rooms?" + query
        );
        await BuildingHierarchyTests.AssertProblemAsync(
            response,
            HttpStatusCode.BadRequest,
            "validation_failed"
        );
    }
}
