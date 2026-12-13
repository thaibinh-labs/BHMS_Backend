using System.Net;
using System.Text.Json;
using BHMS_Backend.Application.FunctionalTests.Properties;
using BHMS_Backend.Application.FunctionalTests.Tenants;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static BHMS_Backend.Application.FunctionalTests.Contracts.ContractFlow;

namespace BHMS_Backend.Application.FunctionalTests.Reports;

public sealed class OperationalReportTests : TestBase
{
    private const string Summary = "/api/v1/reports/operational/summary";
    private const string Rooms = "/api/v1/reports/operational/rooms/search";
    private const string ContractsRoute = "/api/v1/reports/operational/contracts/search";
    private const string Occupants = "/api/v1/reports/operational/occupants/search";

    private static async Task<JsonDocument> PostAsync(
        string token,
        string route,
        object? body = null
    )
    {
        using var response = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            route,
            body ?? new { }
        );
        return await ReadAsync(response, HttpStatusCode.OK);
    }

    private static async Task AddRoomWithStatusAsync(
        Guid propertyId,
        string code,
        RoomStatus status
    )
    {
        var room = Room.Create(
            propertyId,
            null,
            null,
            code,
            "Studio",
            null,
            Money.Create(100),
            2,
            status is RoomStatus.Inactive ? RoomStatus.Inactive : RoomStatus.Available
        );
        await TestApp.AddAsync(room);
        if (status is RoomStatus.Occupied or RoomStatus.PendingMoveIn)
        {
            // These two states are normally reached only through a Contract.
            using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db
                .Rooms.Where(row => row.Id == room.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.Status, status));
        }
    }

    private static async Task SetPlannedEndAsync(Guid contractId, DateOnly? end)
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db
            .Contracts.Where(contract => contract.Id == contractId)
            .ExecuteUpdateAsync(set => set.SetProperty(contract => contract.PlannedEndDate, end));
    }

    private static async Task<Pending> ActivateAsync(Setup setup, DateOnly? plannedEnd = null)
    {
        var pending = await PendingAsync(setup);
        var active = await ActiveAsync(setup, pending, Today);
        if (plannedEnd is not null)
        {
            await SetPlannedEndAsync(active.ContractId, plannedEnd);
        }
        return active;
    }

    private static int Figure(JsonDocument json, string name) =>
        json.RootElement.GetProperty("totals").GetProperty(name).GetInt32();

    private static int Total(JsonDocument json) =>
        json.RootElement.GetProperty("totalCount").GetInt32();

    [Test]
    public async Task SummaryShouldCountRoomsByStatusAndExcludeInactiveFromTheRate()
    {
        var setup = await ArrangeAsync("OPR-ROOMS");
        await AddRoomWithStatusAsync(setup.Property.Id, "R102", RoomStatus.Available);
        await AddRoomWithStatusAsync(setup.Property.Id, "R103", RoomStatus.Occupied);
        await AddRoomWithStatusAsync(setup.Property.Id, "R104", RoomStatus.PendingMoveIn);
        await AddRoomWithStatusAsync(setup.Property.Id, "R105", RoomStatus.Inactive);

        using var json = await PostAsync(setup.Manager, Summary);

        Figure(json, "totalRooms").ShouldBe(5);
        Figure(json, "rentableRooms").ShouldBe(4);
        Figure(json, "availableRooms").ShouldBe(2);
        Figure(json, "occupiedRooms").ShouldBe(1);
        Figure(json, "pendingMoveInRooms").ShouldBe(1);
        Figure(json, "inactiveRooms").ShouldBe(1);
        json.RootElement.GetProperty("totals")
            .GetProperty("occupancyRate")
            .GetDecimal()
            .ShouldBe(25m);
        json.RootElement.GetProperty("generatedAt").ValueKind.ShouldBe(JsonValueKind.String);
    }

    [Test]
    public async Task SummaryShouldCountOnlyActiveContractsAndCurrentOccupantsAndMatchTheDrilldowns()
    {
        var setup = await ArrangeAsync("OPR-ACTIVE");
        var secondRoom = await AddRoomAsync(setup.Property.Id, "R102");
        await ActivateAsync(setup);
        var holder = await TenantTestSupport.CreateIdAsync(
            setup.Manager,
            setup.Property.Id,
            new { fullName = "Lê Văn Cường", phone = "0902 000 111" }
        );
        var roommate = await TenantTestSupport.CreateIdAsync(
            setup.Manager,
            setup.Property.Id,
            new { fullName = "Phạm Thị Dung", phone = "0902 000 222" }
        );
        var ended = await DraftWithAsync(setup, holder, roommate, secondRoom);
        using (
            var submitted = await SendAsync(
                setup.Manager,
                HttpMethod.Post,
                setup,
                $"/{ended.ContractId:D}/submit",
                new { version = await CurrentVersionAsync(setup.Manager, setup, ended.ContractId) }
            )
        )
        {
            ended = await ActiveAsync(
                setup,
                ended with
                {
                    Version = await VersionOfAsync(submitted),
                },
                Today
            );
        }
        using (
            var closed = await SendAsync(
                setup.Manager,
                HttpMethod.Post,
                setup,
                $"/{ended.ContractId:D}/close",
                new
                {
                    actualEndDate = Today,
                    roomTarget = "available",
                    reason = "Hết thuê",
                    version = ended.Version,
                }
            )
        )
        {
            closed.StatusCode.ShouldBe(HttpStatusCode.OK, await closed.Content.ReadAsStringAsync());
        }

        using var summary = await PostAsync(setup.Manager, Summary);
        using var rooms = await PostAsync(setup.Manager, Rooms);
        using var contracts = await PostAsync(setup.Manager, ContractsRoute);
        using var occupants = await PostAsync(setup.Manager, Occupants);

        Figure(summary, "activeContracts").ShouldBe(1);
        Figure(summary, "currentOccupants").ShouldBe(2);
        Total(rooms).ShouldBe(Figure(summary, "totalRooms"));
        Total(contracts).ShouldBe(Figure(summary, "activeContracts"));
        Total(occupants).ShouldBe(Figure(summary, "currentOccupants"));
        var row = occupants.RootElement.GetProperty("items")[0];
        row.GetProperty("tenantName").GetString().ShouldNotBeNullOrEmpty();
    }

    [Test]
    public async Task EndingSoonShouldIncludeBothBoundariesAndExcludeBeyondAndOpenEnded()
    {
        var today = await ArrangeAsync("OPR-END-0");
        var inWindow = await ArrangeAsync("OPR-END-30", today.Owner);
        var beyond = await ArrangeAsync("OPR-END-31", today.Owner);
        var openEnded = await ArrangeAsync("OPR-END-NONE", today.Owner);
        await ActivateAsync(today, Today);
        await ActivateAsync(inWindow, Today.AddDays(30));
        await ActivateAsync(beyond, Today.AddDays(31));
        await ActivateAsync(openEnded);
        var owner = await HierarchyTestSupport.TokenAsync(today.Owner);

        using var summary = await PostAsync(owner, Summary);
        using var soon = await PostAsync(owner, ContractsRoute, new { endingSoon = true });

        Figure(summary, "activeContracts").ShouldBe(4);
        Figure(summary, "contractsEndingSoon").ShouldBe(2);
        Total(soon).ShouldBe(2);
        var byProperty = summary
            .RootElement.GetProperty("properties")
            .EnumerateArray()
            .ToDictionary(
                property => property.GetProperty("code").GetString()!,
                property =>
                    property.GetProperty("figures").GetProperty("contractsEndingSoon").GetInt32()
            );
        byProperty["OPR-END-0"].ShouldBe(1);
        byProperty["OPR-END-30"].ShouldBe(1);
        byProperty["OPR-END-31"].ShouldBe(0);
        byProperty["OPR-END-NONE"].ShouldBe(0);
        byProperty.Values.Sum().ShouldBe(Figure(summary, "contractsEndingSoon"));
    }

    [Test]
    public async Task SelectionShouldBeIntersectedWithTheCallersScope()
    {
        var own = await ArrangeAsync("OPR-SCOPE-A");
        var other = await ArrangeAsync("OPR-SCOPE-B", own.Owner);

        using var both = await PostAsync(
            own.Manager,
            Summary,
            new { propertyIds = new[] { own.Property.Id, other.Property.Id } }
        );
        using var outside = await PostAsync(
            own.Manager,
            Summary,
            new { propertyIds = new[] { other.Property.Id } }
        );
        using var outsideRooms = await PostAsync(
            own.Manager,
            Rooms,
            new { propertyIds = new[] { other.Property.Id } }
        );

        both.RootElement.GetProperty("propertyIds")
            .EnumerateArray()
            .Select(id => id.GetGuid())
            .ShouldBe([own.Property.Id]);
        Figure(both, "totalRooms").ShouldBe(1);
        outside.RootElement.GetProperty("propertyIds").GetArrayLength().ShouldBe(0);
        Figure(outside, "totalRooms").ShouldBe(0);
        Total(outsideRooms).ShouldBe(0);
    }

    [Test]
    public async Task CashierShouldBeForbiddenFromEveryOperationalRouteWithoutAnyAggregate()
    {
        var setup = await ArrangeAsync("OPR-CASHIER");

        foreach (var route in new[] { Summary, Rooms, ContractsRoute, Occupants })
        {
            using var response = await HierarchyTestSupport.SendAsync(
                setup.Cashier,
                HttpMethod.Post,
                route,
                new { }
            );
            var text = await response.Content.ReadAsStringAsync();

            response.StatusCode.ShouldBe(HttpStatusCode.Forbidden, route);
            text.ShouldNotContain("totalRooms", Case.Insensitive);
            text.ShouldNotContain("totalCount", Case.Insensitive);
            text.ShouldNotContain("occupancyRate", Case.Insensitive);
        }
    }

    [Test]
    public async Task ReportResponsesShouldNotBeCached()
    {
        var setup = await ArrangeAsync("OPR-CACHE");

        foreach (var route in new[] { Summary, Rooms, ContractsRoute, Occupants })
        {
            using var response = await HierarchyTestSupport.SendAsync(
                setup.Manager,
                HttpMethod.Post,
                route,
                new { }
            );

            response.StatusCode.ShouldBe(HttpStatusCode.OK, route);
            response.Headers.CacheControl.ShouldNotBeNull();
            response.Headers.CacheControl.NoStore.ShouldBeTrue();
        }
    }

    [Test]
    public async Task InvalidInputShouldFailWithFieldLevelErrors()
    {
        var setup = await ArrangeAsync("OPR-INVALID");
        var cases = new (string Route, object Body, string Field)[]
        {
            (Rooms, new { pageSize = 101 }, "PageSize"),
            (Rooms, new { page = 0 }, "Page"),
            (Rooms, new { status = "broken" }, "Status"),
            (ContractsRoute, new { startFrom = "2026-05-02", startTo = "2026-05-01" }, "StartTo"),
            (Occupants, new { roomId = Guid.Empty }, "RoomId"),
            (Summary, new { propertyIds = new[] { Guid.Empty } }, "PropertyIds"),
            (
                Summary,
                new { propertyIds = Enumerable.Range(0, 51).Select(_ => Guid.NewGuid()).ToArray() },
                "PropertyIds"
            ),
        };

        foreach (var (route, body, field) in cases)
        {
            using var response = await HierarchyTestSupport.SendAsync(
                setup.Manager,
                HttpMethod.Post,
                route,
                body
            );
            using var problem = await ReadAsync(response, HttpStatusCode.BadRequest);

            problem
                .RootElement.GetProperty("errors")
                .ToString()
                .ShouldContain(field, Case.Insensitive, $"{route} {field}");
        }
    }

    [Test]
    public async Task ContractsShouldBeListedOnePropertyAfterAnotherEvenWhenTheirEndDatesInterleave()
    {
        var first = await ArrangeAsync("OPR-ORD-A");
        var second = await ArrangeAsync("OPR-ORD-B", first.Owner);
        await ActivateAsync(first, Today.AddDays(20));
        await ActivateAsync(second, Today.AddDays(5));
        var owner = await HierarchyTestSupport.TokenAsync(first.Owner);

        var codes = new List<string>();
        for (var page = 1; page <= 2; page++)
        {
            using var json = await PostAsync(owner, ContractsRoute, new { page, pageSize = 1 });
            var row = json.RootElement.GetProperty("items")[0];
            codes.Add(row.GetProperty("propertyCode").GetString()!);
            row.GetProperty("propertyName").GetString().ShouldNotBeNullOrWhiteSpace();
        }

        codes.ShouldBe(["OPR-ORD-A", "OPR-ORD-B"]);
    }
}
