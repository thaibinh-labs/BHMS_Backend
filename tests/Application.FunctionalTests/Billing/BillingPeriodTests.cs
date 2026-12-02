using System.Net;
using System.Text.Json;
using BHMS_Backend.Application.FunctionalTests.Contracts;
using BHMS_Backend.Application.FunctionalTests.Properties;
using static BHMS_Backend.Application.FunctionalTests.Tenants.TenantTestSupport;

namespace BHMS_Backend.Application.FunctionalTests.Billing;

/// <summary>
/// The tests open last month as the first period, so its whole reading window up to its end is
/// already in the past, and this month as the next one.
/// </summary>
public sealed class BillingPeriodTests : TestBase
{
    private static readonly DateOnly s_today = ContractFlow.Today;
    private static readonly DateOnly s_lastStart = new DateOnly(
        s_today.Year,
        s_today.Month,
        1
    ).AddMonths(-1);
    private static readonly DateOnly s_lastEnd = s_lastStart.AddMonths(1).AddDays(-1);

    private sealed record Arranged(
        ContractFlow.Setup Setup,
        Guid VacantRoom,
        Guid RentedMeter,
        Guid VacantMeter,
        Guid PeriodId
    );

    private static string Periods(Guid propertyId) =>
        $"/api/v1/properties/{propertyId:D}/billing-periods";

    private static string Readings(Guid propertyId) =>
        $"/api/v1/properties/{propertyId:D}/meter-readings";

    /// <summary>
    /// R101 has a moved-in Contract charged by its electricity Meter, R102 is vacant; each Room
    /// has an electricity Meter at 100.
    /// </summary>
    private static async Task<Arranged> ArrangeAsync(string code)
    {
        var setup = await ContractFlow.ArrangeAsync(code);
        var vacant = await ContractFlow.AddRoomAsync(setup.Property.Id, "R102");
        await ContractFlow.ActiveAsync(
            setup,
            await ContractFlow.PendingAsync(setup),
            ContractFlow.Start
        );
        await BillingTestSupport.PricedServiceAsync(
            setup,
            "DIEN",
            "electricity",
            $"{s_lastStart:yyyy-MM}",
            new { method = "metered_room", unitPrice = 3500 }
        );
        var rented = await MeterAsync(setup, "E-1", setup.RoomId);
        var empty = await MeterAsync(setup, "E-2", vacant);
        var period = await OpenAsync(setup, new { startDate = s_lastStart });
        return new Arranged(setup, vacant, rented, empty, period);
    }

    private static async Task<Guid> MeterAsync(ContractFlow.Setup setup, string code, Guid room)
    {
        using var response = await CreateAsync(
            setup.Manager,
            setup.Property.Id,
            new
            {
                code,
                utility = "electricity",
                roomId = room,
                initialReadingDate = s_lastStart.AddDays(-1),
                initialReadingValue = 100,
            },
            route: $"/api/v1/properties/{setup.Property.Id:D}/meters"
        );
        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.Created, text);
        return JsonDocument.Parse(text).RootElement.GetProperty("id").GetGuid();
    }

    private static Task<HttpResponseMessage> OpenRawAsync(ContractFlow.Setup setup, object body) =>
        CreateAsync(setup.Manager, setup.Property.Id, body, route: Periods(setup.Property.Id));

    private static async Task<Guid> OpenAsync(ContractFlow.Setup setup, object body)
    {
        using var response = await OpenRawAsync(setup, body);
        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.Created, text);
        return JsonDocument.Parse(text).RootElement.GetProperty("id").GetGuid();
    }

    private static async Task<JsonElement> SheetAsync(string token, Arranged arranged)
    {
        using var response = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Get,
            $"{Periods(arranged.Setup.Property.Id)}/{arranged.PeriodId:D}/reading-sheet"
        );
        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
        return JsonDocument.Parse(text).RootElement;
    }

    private static Task<HttpResponseMessage> RecordRawAsync(
        string token,
        Arranged arranged,
        params object[] rows
    ) =>
        HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            $"{Periods(arranged.Setup.Property.Id)}/{arranged.PeriodId:D}/readings",
            new { readings = rows }
        );

    private static async Task<JsonElement> RecordAsync(
        string token,
        Arranged arranged,
        params object[] rows
    )
    {
        using var response = await RecordRawAsync(token, arranged, rows);
        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
        return JsonDocument.Parse(text).RootElement;
    }

    private static object Row(Guid meter, long value, DateOnly? on = null) =>
        new
        {
            meterId = meter,
            readingDate = on ?? s_lastEnd,
            value,
        };

    private static JsonElement RowOf(JsonElement sheet, Guid meter) =>
        sheet
            .GetProperty("rows")
            .EnumerateArray()
            .Single(row => row.GetProperty("meterId").GetGuid() == meter);

    private static string[] Reasons(JsonElement result) =>
        [
            .. result
                .GetProperty("rejected")
                .EnumerateArray()
                .Select(row => row.GetProperty("reason").GetString()!),
        ];

    [Test]
    public async Task PeriodsShouldOpenInOrderOnlyOnceTheirFirstDayHasArrived()
    {
        var arranged = await ArrangeAsync("BP-OPEN");
        var setup = arranged.Setup;

        using (var startless = await OpenRawAsync(setup, new { startDate = s_today }))
        {
            await ProblemAsync(startless, HttpStatusCode.BadRequest, "validation_failed");
        }
        await OpenAsync(setup, new { });
        using (var early = await OpenRawAsync(setup, new { }))
        {
            await ProblemAsync(early, HttpStatusCode.Conflict, "lifecycle_conflict");
        }
        using var list = await HierarchyTestSupport.SendAsync(
            setup.Cashier,
            HttpMethod.Get,
            Periods(setup.Property.Id)
        );
        var page = JsonDocument.Parse(await list.Content.ReadAsStringAsync()).RootElement;
        page.GetProperty("items")
            .EnumerateArray()
            .Select(item => item.GetProperty("code").GetString())
            .ShouldBe([$"{s_today:yyyy-MM}", $"{s_lastStart:yyyy-MM}"]);
        var first = page.GetProperty("items")[1];
        first.GetProperty("startDate").GetString().ShouldBe(s_lastStart.ToString("yyyy-MM-dd"));
        first.GetProperty("endDate").GetString().ShouldBe(s_lastEnd.ToString("yyyy-MM-dd"));
        first.GetProperty("status").GetString().ShouldBe("open");
    }

    [Test]
    public async Task ReadingsShouldBeRecordedInBulkWithAReasonForEachRejectedRow()
    {
        var arranged = await ArrangeAsync("BP-READ");
        var token = arranged.Setup.Manager;

        var sheet = await SheetAsync(arranged.Setup.Cashier, arranged);
        sheet.GetProperty("missingCount").GetInt32().ShouldBe(1);
        RowOf(sheet, arranged.RentedMeter).GetProperty("required").GetBoolean().ShouldBeTrue();
        RowOf(sheet, arranged.VacantMeter).GetProperty("required").GetBoolean().ShouldBeFalse();

        var first = await RecordAsync(
            token,
            arranged,
            Row(arranged.RentedMeter, 145),
            Row(arranged.RentedMeter, 150),
            Row(arranged.VacantMeter, 120, s_lastEnd.AddDays(-6)),
            Row(Guid.NewGuid(), 1)
        );
        first.GetProperty("recorded").GetArrayLength().ShouldBe(1);
        Reasons(first).ShouldBe(["repeated_in_request", "date_invalid", "meter_not_found"]);
        var second = await RecordAsync(
            token,
            arranged,
            Row(arranged.RentedMeter, 160),
            Row(arranged.VacantMeter, 99)
        );
        second.GetProperty("recorded").GetArrayLength().ShouldBe(0);
        Reasons(second).ShouldBe(["already_recorded", "value_invalid"]);

        sheet = await SheetAsync(arranged.Setup.Cashier, arranged);
        sheet.GetProperty("missingCount").GetInt32().ShouldBe(0);
        var row = RowOf(sheet, arranged.RentedMeter);
        row.GetProperty("previousValue").GetInt64().ShouldBe(100);
        row.GetProperty("value").GetInt64().ShouldBe(145);
        row.GetProperty("consumption").GetInt64().ShouldBe(45);
        using var cashier = await RecordRawAsync(
            arranged.Setup.Cashier,
            arranged,
            Row(arranged.VacantMeter, 130)
        );
        cashier.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Test]
    public async Task AMeterInstalledAfterThePeriodEndShouldStayOutOfThePeriod()
    {
        var arranged = await ArrangeAsync("BP-LATE");
        var setup = arranged.Setup;
        var room = await ContractFlow.AddRoomAsync(setup.Property.Id, "R103");
        using var created = await CreateAsync(
            setup.Manager,
            setup.Property.Id,
            new
            {
                code = "E-3",
                utility = "electricity",
                roomId = room,
                // The day after the period end is still inside its reading window.
                initialReadingDate = s_lastEnd.AddDays(1),
                initialReadingValue = 500,
            },
            route: $"/api/v1/properties/{setup.Property.Id:D}/meters"
        );
        var text = await created.Content.ReadAsStringAsync();
        created.StatusCode.ShouldBe(HttpStatusCode.Created, text);
        var late = JsonDocument.Parse(text).RootElement.GetProperty("id").GetGuid();

        var sheet = await SheetAsync(setup.Cashier, arranged);
        sheet
            .GetProperty("rows")
            .EnumerateArray()
            .Select(row => row.GetProperty("meterId").GetGuid())
            .ShouldNotContain(late);
        var result = await RecordAsync(
            setup.Manager,
            arranged,
            Row(late, 510, s_lastEnd.AddDays(1))
        );
        result.GetProperty("recorded").GetArrayLength().ShouldBe(0);
        Reasons(result).ShouldBe(["meter_not_in_period"]);
    }

    [Test]
    public async Task ACorrectionShouldSupersedeTheReadingAndKeepItsHistory()
    {
        var arranged = await ArrangeAsync("BP-CORR");
        var token = arranged.Setup.Manager;
        var recorded = await RecordAsync(token, arranged, Row(arranged.RentedMeter, 145));
        var original = recorded.GetProperty("recorded")[0].GetProperty("readingId").GetGuid();

        using (var below = await CorrectAsync(token, arranged, original, 90))
        {
            await ProblemAsync(below, HttpStatusCode.BadRequest, "validation_failed");
        }
        Guid corrected;
        using (var ok = await CorrectAsync(token, arranged, original, 140))
        {
            var text = await ok.Content.ReadAsStringAsync();
            ok.StatusCode.ShouldBe(HttpStatusCode.Created, text);
            var json = JsonDocument.Parse(text).RootElement;
            corrected = json.GetProperty("id").GetGuid();
            json.GetProperty("reason").GetString().ShouldBe("Đọc nhầm số");
        }
        using (var again = await CorrectAsync(token, arranged, original, 141))
        {
            await ProblemAsync(again, HttpStatusCode.Conflict, "lifecycle_conflict");
        }

        var row = RowOf(await SheetAsync(token, arranged), arranged.RentedMeter);
        row.GetProperty("readingId").GetGuid().ShouldBe(corrected);
        row.GetProperty("consumption").GetInt64().ShouldBe(40);
        using var search = await HierarchyTestSupport.SendAsync(
            arranged.Setup.Cashier,
            HttpMethod.Post,
            $"{Readings(arranged.Setup.Property.Id)}/search",
            new { meterId = arranged.RentedMeter, context = "periodic" }
        );
        var items = JsonDocument
            .Parse(await search.Content.ReadAsStringAsync())
            .RootElement.GetProperty("items")
            .EnumerateArray()
            .ToArray();
        items.Length.ShouldBe(2);
        var old = items.Single(item => item.GetProperty("id").GetGuid() == original);
        old.GetProperty("status").GetString().ShouldBe("superseded");
        old.GetProperty("supersededById").GetGuid().ShouldBe(corrected);
    }

    [Test]
    public async Task ARequiredMeterShouldNotStopBeforeItsOpenPeriodHasAReading()
    {
        var arranged = await ArrangeAsync("BP-STOP");
        var token = arranged.Setup.Manager;

        using (var blocked = await StopAsync(token, arranged, arranged.RentedMeter))
        {
            await ProblemAsync(blocked, HttpStatusCode.Conflict, "lifecycle_conflict");
        }
        using (var vacant = await StopAsync(token, arranged, arranged.VacantMeter))
        {
            vacant.StatusCode.ShouldBe(HttpStatusCode.OK);
        }
        await RecordAsync(token, arranged, Row(arranged.RentedMeter, 145));
        using var allowed = await StopAsync(token, arranged, arranged.RentedMeter);
        allowed.StatusCode.ShouldBe(HttpStatusCode.OK, await allowed.Content.ReadAsStringAsync());
    }

    private static Task<HttpResponseMessage> CorrectAsync(
        string token,
        Arranged arranged,
        Guid readingId,
        long value
    ) =>
        HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            $"{Readings(arranged.Setup.Property.Id)}/{readingId:D}/correct",
            new
            {
                readingDate = s_lastEnd,
                value,
                reason = "Đọc nhầm số",
            }
        );

    private static async Task<HttpResponseMessage> StopAsync(
        string token,
        Arranged arranged,
        Guid meterId
    )
    {
        var route = $"/api/v1/properties/{arranged.Setup.Property.Id:D}/meters/{meterId:D}";
        using var detail = await HierarchyTestSupport.SendAsync(token, HttpMethod.Get, route);
        var version = JsonDocument
            .Parse(await detail.Content.ReadAsStringAsync())
            .RootElement.GetProperty("version")
            .GetUInt32();
        return await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Put,
            $"{route}/status",
            new
            {
                isActive = false,
                reason = "Thôi dùng",
                version,
            }
        );
    }
}
