using System.Net;
using System.Text.Json;
using BHMS_Backend.Application.FunctionalTests.Contracts;
using BHMS_Backend.Application.FunctionalTests.Properties;
using static BHMS_Backend.Application.FunctionalTests.Billing.BillingTestSupport;
using static BHMS_Backend.Application.FunctionalTests.Tenants.TenantTestSupport;

namespace BHMS_Backend.Application.FunctionalTests.Billing;

/// <summary>Charges of last month, so its whole reading window is already in the past.</summary>
public sealed class ChargeTests : TestBase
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
        Guid ContractId,
        Guid Meter,
        Guid Internet,
        Guid Laundry,
        Guid PeriodId
    );

    private static string Period(Arranged arranged) =>
        $"/api/v1/properties/{arranged.Setup.Property.Id:D}/billing-periods/{arranged.PeriodId:D}";

    private static async Task<Arranged> ArrangeAsync(string code)
    {
        var setup = await ContractFlow.ArrangeAsync(code);
        var month = $"{s_lastStart:yyyy-MM}";
        await PricedServiceAsync(
            setup,
            "DIEN",
            "electricity",
            month,
            new { method = "metered_room", unitPrice = 3500 }
        );
        var internet = await PricedServiceAsync(
            setup,
            "NET",
            "other",
            month,
            new { method = "fixed_per_room", fixedAmount = 100_000 }
        );
        var laundry = await PricedServiceAsync(
            setup,
            "GIAT",
            "other",
            month,
            new { method = "quantity", unitPrice = 20_000 }
        );
        var active = await ContractFlow.ActiveAsync(
            setup,
            await ContractFlow.PendingAsync(setup),
            ContractFlow.Start
        );
        Guid meter;
        using (
            var created = await CreateAsync(
                setup.Manager,
                setup.Property.Id,
                new
                {
                    roomId = setup.RoomId,
                    code = "E-1",
                    utility = "electricity",
                    initialReadingDate = s_lastStart.AddDays(-1),
                    initialReadingValue = 100,
                },
                route: $"/api/v1/properties/{setup.Property.Id:D}/meters"
            )
        )
        {
            meter = (await ReadAsync(created, HttpStatusCode.Created)).GetProperty("id").GetGuid();
        }
        Guid period;
        using (
            var opened = await CreateAsync(
                setup.Manager,
                setup.Property.Id,
                new { startDate = s_lastStart },
                route: $"/api/v1/properties/{setup.Property.Id:D}/billing-periods"
            )
        )
        {
            period = (await ReadAsync(opened, HttpStatusCode.Created)).GetProperty("id").GetGuid();
        }
        return new Arranged(setup, active.ContractId, meter, internet, laundry, period);
    }

    private static async Task<JsonElement> ChargesAsync(Arranged arranged)
    {
        using var response = await HierarchyTestSupport.SendAsync(
            arranged.Setup.Cashier,
            HttpMethod.Get,
            $"{Period(arranged)}/charges"
        );
        return (await ReadAsync(response, HttpStatusCode.OK))
            .GetProperty("contracts")
            .EnumerateArray()
            .Single();
    }

    private static Task<HttpResponseMessage> UsageAsync(Arranged arranged, long quantity) =>
        HierarchyTestSupport.SendAsync(
            arranged.Setup.Manager,
            HttpMethod.Post,
            $"{Period(arranged)}/usages",
            new
            {
                contractId = arranged.ContractId,
                serviceId = arranged.Laundry,
                quantity,
            }
        );

    private static JsonElement ChargeOf(JsonElement contract, string code) =>
        contract
            .GetProperty("charges")
            .EnumerateArray()
            .Single(charge => charge.GetProperty("serviceCode").GetString() == code);

    [Test]
    public async Task ThePreviewShouldPriceEachServiceAndListWhatIsMissing()
    {
        var arranged = await ArrangeAsync("CHG-PRE");

        var before = await ChargesAsync(arranged);
        before
            .GetProperty("blockers")
            .EnumerateArray()
            .ShouldHaveSingleItem()
            .GetProperty("code")
            .GetString()
            .ShouldBe("missing_reading");

        using (
            var reading = await HierarchyTestSupport.SendAsync(
                arranged.Setup.Manager,
                HttpMethod.Post,
                $"{Period(arranged)}/readings",
                new
                {
                    readings = new[]
                    {
                        new
                        {
                            meterId = arranged.Meter,
                            readingDate = s_lastEnd,
                            value = 145,
                        },
                    },
                }
            )
        )
        {
            await ReadAsync(reading, HttpStatusCode.OK);
        }
        Guid usageId;
        using (var usage = await UsageAsync(arranged, 3))
        {
            usageId = (await ReadAsync(usage, HttpStatusCode.Created)).GetProperty("id").GetGuid();
        }
        using (var twice = await UsageAsync(arranged, 4))
        {
            await ProblemAsync(twice, HttpStatusCode.Conflict, "duplicate_resource");
        }
        using (
            var corrected = await HierarchyTestSupport.SendAsync(
                arranged.Setup.Manager,
                HttpMethod.Post,
                $"{Period(arranged)}/usages/{usageId:D}/correct",
                new { quantity = 2, reason = "Ghi nhầm" }
            )
        )
        {
            await ReadAsync(corrected, HttpStatusCode.Created);
        }

        var contract = await ChargesAsync(arranged);
        contract.GetProperty("blockers").GetArrayLength().ShouldBe(0);
        var electricity = ChargeOf(contract, "DIEN");
        electricity.GetProperty("quantity").GetInt64().ShouldBe(45);
        electricity.GetProperty("amount").GetInt64().ShouldBe(45 * 3500);
        ChargeOf(contract, "GIAT").GetProperty("amount").GetInt64().ShouldBe(2 * 20_000);
        var days =
            s_lastEnd.AddDays(1).DayNumber
            - (ContractFlow.Start > s_lastStart ? ContractFlow.Start : s_lastStart).DayNumber;
        var internet = ChargeOf(contract, "NET");
        internet.GetProperty("chargeableDays").GetInt32().ShouldBe(days);
        internet
            .GetProperty("amount")
            .GetInt64()
            .ShouldBe(
                (long)
                    decimal.Round(
                        100_000m * days / DateTime.DaysInMonth(s_lastStart.Year, s_lastStart.Month),
                        MidpointRounding.AwayFromZero
                    )
            );
    }

    [Test]
    public async Task UsageShouldOnlyGoToQuantityServicesOfAnOpenPeriod()
    {
        var arranged = await ArrangeAsync("CHG-USE");

        using var electricity = await HierarchyTestSupport.SendAsync(
            arranged.Setup.Manager,
            HttpMethod.Post,
            $"{Period(arranged)}/usages",
            new
            {
                contractId = arranged.ContractId,
                serviceId = (await ServiceIdAsync(arranged, "DIEN")),
                quantity = 1,
            }
        );
        await ProblemAsync(electricity, HttpStatusCode.BadRequest, "validation_failed");
        using var cashier = await HierarchyTestSupport.SendAsync(
            arranged.Setup.Cashier,
            HttpMethod.Post,
            $"{Period(arranged)}/usages",
            new
            {
                contractId = arranged.ContractId,
                serviceId = arranged.Laundry,
                quantity = 1,
            }
        );
        cashier.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private static async Task<Guid> ServiceIdAsync(Arranged arranged, string code)
    {
        using var list = await HierarchyTestSupport.SendAsync(
            arranged.Setup.Manager,
            HttpMethod.Get,
            $"/api/v1/properties/{arranged.Setup.Property.Id:D}/services"
        );
        return (await ReadAsync(list, HttpStatusCode.OK))
            .EnumerateArray()
            .Single(service => service.GetProperty("code").GetString() == code)
            .GetProperty("id")
            .GetGuid();
    }
}
