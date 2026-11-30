using System.Net;
using System.Text.Json;
using BHMS_Backend.Application.FunctionalTests.Contracts;
using BHMS_Backend.Application.FunctionalTests.Properties;
using static BHMS_Backend.Application.FunctionalTests.Tenants.TenantTestSupport;

namespace BHMS_Backend.Application.FunctionalTests.Billing;

public sealed class HandoverReadingTests : TestBase
{
    private static readonly DateOnly s_moveIn = ContractFlow.Start.AddDays(2);

    private static async Task<Guid> MeterAsync(
        ContractFlow.Setup setup,
        string code,
        Guid room,
        string utility = "electricity"
    )
    {
        using var response = await CreateAsync(
            setup.Manager,
            setup.Property.Id,
            new
            {
                roomId = room,
                code,
                utility,
                initialReadingDate = ContractFlow.Start,
                initialReadingValue = 100,
            },
            route: $"/api/v1/properties/{setup.Property.Id:D}/meters"
        );
        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.Created, text);
        return JsonDocument.Parse(text).RootElement.GetProperty("id").GetGuid();
    }

    private static object[] Values(params (Guid Meter, long Value)[] rows) =>
        [.. rows.Select(row => (object)new { meterId = row.Meter, value = row.Value })];

    private static Task<HttpResponseMessage> ActivateAsync(
        ContractFlow.Setup setup,
        ContractFlow.Pending pending,
        DateOnly? moveIn,
        object[] readings
    ) =>
        ContractFlow.SendAsync(
            setup.Manager,
            HttpMethod.Post,
            setup,
            $"/{pending.ContractId:D}/activate",
            new
            {
                signedOn = ContractFlow.Start,
                moveInDate = moveIn,
                version = pending.Version,
                readings,
            }
        );

    private static async Task<HttpResponseMessage> CloseAsync(
        ContractFlow.Setup setup,
        Guid contractId,
        object[] readings
    ) =>
        await ContractFlow.SendAsync(
            setup.Manager,
            HttpMethod.Post,
            setup,
            $"/{contractId:D}/close",
            new
            {
                actualEndDate = ContractFlow.Today,
                roomTarget = "available",
                reason = "Hết hợp đồng",
                version = await ContractFlow.CurrentVersionAsync(setup.Manager, setup, contractId),
                readings,
            }
        );

    private static async Task<JsonElement[]> ReadingsOfAsync(ContractFlow.Setup setup, Guid meterId)
    {
        using var detail = await HierarchyTestSupport.SendAsync(
            setup.Manager,
            HttpMethod.Get,
            $"/api/v1/properties/{setup.Property.Id:D}/meters/{meterId:D}"
        );
        var text = await detail.Content.ReadAsStringAsync();
        detail.StatusCode.ShouldBe(HttpStatusCode.OK, text);
        return [.. JsonDocument.Parse(text).RootElement.GetProperty("readings").EnumerateArray()];
    }

    [Test]
    public async Task AMoveInShouldRecordAReadingForEachRoomMeterOrChangeNothing()
    {
        var setup = await ContractFlow.ArrangeAsync("HO-IN");
        var other = await ContractFlow.AddRoomAsync(setup.Property.Id, "R102");
        var roomMeter = await MeterAsync(setup, "E-1", setup.RoomId);
        await MeterAsync(setup, "E-2", other);
        var pending = await ContractFlow.PendingAsync(setup);

        using (
            var detail = await ContractFlow.DetailAsync(setup.Manager, setup, pending.ContractId)
        )
        {
            var meters = detail.RootElement.GetProperty("handoverMeters");
            // Only the Meters of this Contract's Room.
            meters.GetArrayLength().ShouldBe(1);
            meters[0].GetProperty("meterId").GetGuid().ShouldBe(roomMeter);
            meters[0].GetProperty("latestValue").GetInt64().ShouldBe(100);
        }
        using (var missing = await ActivateAsync(setup, pending, s_moveIn, []))
        {
            var problem = await ProblemAsync(
                missing,
                HttpStatusCode.BadRequest,
                "validation_failed"
            );
            problem
                .RootElement.GetProperty("errors")
                .TryGetProperty("Readings", out _)
                .ShouldBeTrue();
        }
        using (var below = await ActivateAsync(setup, pending, s_moveIn, Values((roomMeter, 99))))
        {
            await ProblemAsync(below, HttpStatusCode.BadRequest, "validation_failed");
        }
        (await ContractFlow.RoomStatusAsync(setup.RoomId)).ShouldBe("available");
        using (var unexpected = await ActivateAsync(setup, pending, null, Values((roomMeter, 120))))
        {
            await ProblemAsync(unexpected, HttpStatusCode.BadRequest, "validation_failed");
        }

        using var ok = await ActivateAsync(setup, pending, s_moveIn, Values((roomMeter, 120)));
        ok.StatusCode.ShouldBe(HttpStatusCode.OK, await ok.Content.ReadAsStringAsync());
        (await ContractFlow.RoomStatusAsync(setup.RoomId)).ShouldBe("occupied");
        var last = (await ReadingsOfAsync(setup, roomMeter)).Last();
        last.GetProperty("context").GetString().ShouldBe("move_in");
        last.GetProperty("value").GetInt64().ShouldBe(120);
        last.GetProperty("readingDate").GetString().ShouldBe(s_moveIn.ToString("yyyy-MM-dd"));
    }

    [Test]
    public async Task ClosureShouldNeedAMoveOutReadingForEveryMeterOfTheRoom()
    {
        var setup = await ContractFlow.ArrangeAsync("HO-OUT");
        var roomMeter = await MeterAsync(setup, "E-1", setup.RoomId);
        var water = await MeterAsync(setup, "W-1", setup.RoomId, "water");
        var pending = await ContractFlow.PendingAsync(setup);
        using (
            var activated = await ActivateAsync(
                setup,
                pending,
                s_moveIn,
                Values((roomMeter, 120), (water, 100))
            )
        )
        {
            activated.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        using (
            var detail = await ContractFlow.DetailAsync(setup.Manager, setup, pending.ContractId)
        )
        {
            detail
                .RootElement.GetProperty("handoverMeters")
                .EnumerateArray()
                .Select(meter => meter.GetProperty("meterId").GetGuid())
                .ShouldBe([roomMeter, water], ignoreOrder: true);
        }
        // AC-MG04-009: a missing reading refuses the closure and changes nothing.
        using (var missing = await CloseAsync(setup, pending.ContractId, Values((roomMeter, 150))))
        {
            await ProblemAsync(missing, HttpStatusCode.BadRequest, "validation_failed");
        }
        (await ContractFlow.RoomStatusAsync(setup.RoomId)).ShouldBe("occupied");
        using (
            var below = await CloseAsync(
                setup,
                pending.ContractId,
                Values((roomMeter, 110), (water, 300))
            )
        )
        {
            await ProblemAsync(below, HttpStatusCode.BadRequest, "validation_failed");
        }

        using var ok = await CloseAsync(
            setup,
            pending.ContractId,
            Values((roomMeter, 150), (water, 300))
        );
        ok.StatusCode.ShouldBe(HttpStatusCode.OK, await ok.Content.ReadAsStringAsync());
        (await ContractFlow.RoomStatusAsync(setup.RoomId)).ShouldBe("available");
        var roomLast = (await ReadingsOfAsync(setup, roomMeter)).Last();
        roomLast.GetProperty("context").GetString().ShouldBe("move_out");
        roomLast.GetProperty("value").GetInt64().ShouldBe(150);
        (await ReadingsOfAsync(setup, water)).Last().GetProperty("value").GetInt64().ShouldBe(300);
    }

    [Test]
    public async Task AContractNobodyMovedIntoShouldCloseWithoutReadings()
    {
        var setup = await ContractFlow.ArrangeAsync("HO-NONE");
        var roomMeter = await MeterAsync(setup, "E-1", setup.RoomId);
        var active = await ContractFlow.ActiveAsync(setup, await ContractFlow.PendingAsync(setup));

        using (var detail = await ContractFlow.DetailAsync(setup.Manager, setup, active.ContractId))
        {
            // Still waiting for the move-in, so the move-in Meters are listed.
            detail.RootElement.GetProperty("handoverMeters").GetArrayLength().ShouldBe(1);
        }
        using (var extra = await CloseAsync(setup, active.ContractId, Values((roomMeter, 120))))
        {
            await ProblemAsync(extra, HttpStatusCode.BadRequest, "validation_failed");
        }
        using var ok = await CloseAsync(setup, active.ContractId, []);
        ok.StatusCode.ShouldBe(HttpStatusCode.OK, await ok.Content.ReadAsStringAsync());
    }
}
