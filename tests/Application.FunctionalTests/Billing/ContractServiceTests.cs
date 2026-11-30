using System.Net;
using System.Text.Json;
using BHMS_Backend.Application.FunctionalTests.Contracts;
using BHMS_Backend.Application.FunctionalTests.Properties;
using static BHMS_Backend.Application.FunctionalTests.Tenants.TenantTestSupport;

namespace BHMS_Backend.Application.FunctionalTests.Billing;

public sealed class ContractServiceTests : TestBase
{
    private static string Services(Guid propertyId) =>
        $"/api/v1/properties/{propertyId:D}/services";

    private static string ContractServices(Guid propertyId, Guid contractId) =>
        $"/api/v1/properties/{propertyId:D}/contracts/{contractId:D}/services";

    private static async Task<JsonElement> ReadAsync(
        HttpResponseMessage response,
        HttpStatusCode status
    )
    {
        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(status, text);
        return JsonDocument.Parse(text).RootElement;
    }

    private sealed record Priced(Guid ServiceId, Guid Standard, Guid Discount);

    /// <summary>An electricity service at 3 500 by default and 3 000 on a discount series.</summary>
    private static async Task<Priced> PriceAsync(ContractFlow.Setup setup)
    {
        var propertyId = setup.Property.Id;
        using (
            var created = await CreateAsync(
                setup.Manager,
                propertyId,
                new
                {
                    code = "DIEN",
                    name = "Điện",
                    category = "electricity",
                    seriesName = "Giá chung",
                    timing = "arrears",
                },
                route: Services(propertyId)
            )
        )
        {
            await ReadAsync(created, HttpStatusCode.Created);
        }
        using var list = await HierarchyTestSupport.SendAsync(
            setup.Manager,
            HttpMethod.Get,
            Services(propertyId)
        );
        var service = (await ReadAsync(list, HttpStatusCode.OK))[0];
        var serviceId = service.GetProperty("id").GetGuid();
        var standard = service.GetProperty("series")[0].GetProperty("id").GetGuid();
        Guid discount;
        using (
            var series = await HierarchyTestSupport.SendAsync(
                setup.Manager,
                HttpMethod.Post,
                $"{Services(propertyId)}/{serviceId:D}/series",
                new { name = "Giá ưu đãi", timing = "arrears" }
            )
        )
        {
            discount = (await ReadAsync(series, HttpStatusCode.Created))
                .GetProperty("id")
                .GetGuid();
        }
        foreach (var (seriesId, price) in new[] { (standard, 3500L), (discount, 3000L) })
        {
            using var version = await HierarchyTestSupport.SendAsync(
                setup.Manager,
                HttpMethod.Post,
                $"{Services(propertyId)}/{serviceId:D}/series/{seriesId:D}/versions",
                new
                {
                    startMonth = "2026-01",
                    method = "metered_room",
                    unitPrice = price,
                }
            );
            var json = await ReadAsync(version, HttpStatusCode.Created);
            using var published = await HierarchyTestSupport.SendAsync(
                setup.Manager,
                HttpMethod.Post,
                $"{Services(propertyId)}/{serviceId:D}/versions/{json.GetProperty("id").GetGuid():D}/publish",
                new { version = json.GetProperty("version").GetUInt32() }
            );
            await ReadAsync(published, HttpStatusCode.OK);
        }
        return new Priced(serviceId, standard, discount);
    }

    private static Task<HttpResponseMessage> AssignAsync(
        string token,
        ContractFlow.Setup setup,
        Guid contractId,
        Guid serviceId,
        string startMonth,
        string choice,
        Guid? seriesId = null
    ) =>
        HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            ContractServices(setup.Property.Id, contractId),
            new
            {
                serviceId,
                startMonth,
                choice,
                seriesId,
                reason = "Thỏa thuận riêng",
            }
        );

    private static async Task<JsonElement> AtAsync(
        string token,
        ContractFlow.Setup setup,
        Guid contractId,
        string month
    )
    {
        using var response = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Get,
            $"{ContractServices(setup.Property.Id, contractId)}?month={month}"
        );
        return (await ReadAsync(response, HttpStatusCode.OK)).GetProperty("services")[0];
    }

    [Test]
    public async Task AContractShouldUseTheDefaultSeriesUntilAnAssignmentStartsAndKeepTheHistory()
    {
        var setup = await ContractFlow.ArrangeAsync("CSV-USE");
        var priced = await PriceAsync(setup);
        var contract = (await ContractFlow.DraftAsync(setup)).ContractId;

        foreach (
            var (month, choice, series) in new (string, string, Guid?)[]
            {
                ("2026-03", "series", priced.Discount),
                ("2026-06", "not_applicable", null),
                ("2026-09", "default", null),
            }
        )
        {
            using var assigned = await AssignAsync(
                setup.Manager,
                setup,
                contract,
                priced.ServiceId,
                month,
                choice,
                series
            );
            await ReadAsync(assigned, HttpStatusCode.Created);
        }

        var january = await AtAsync(setup.Cashier, setup, contract, "2026-01");
        january.GetProperty("source").GetString().ShouldBe("default");
        january.GetProperty("version").GetProperty("unitPrice").GetInt64().ShouldBe(3500);
        var april = await AtAsync(setup.Cashier, setup, contract, "2026-04");
        april.GetProperty("source").GetString().ShouldBe("assignment");
        april.GetProperty("seriesId").GetGuid().ShouldBe(priced.Discount);
        april.GetProperty("version").GetProperty("unitPrice").GetInt64().ShouldBe(3000);
        (await AtAsync(setup.Cashier, setup, contract, "2026-07"))
            .GetProperty("applies")
            .GetBoolean()
            .ShouldBeFalse();
        (await AtAsync(setup.Cashier, setup, contract, "2026-10"))
            .GetProperty("seriesId")
            .GetGuid()
            .ShouldBe(priced.Standard);

        using var history = await HierarchyTestSupport.SendAsync(
            setup.Cashier,
            HttpMethod.Get,
            ContractServices(setup.Property.Id, contract)
        );
        (await ReadAsync(history, HttpStatusCode.OK))
            .GetProperty("assignments")
            .GetArrayLength()
            .ShouldBe(3);
    }

    [Test]
    public async Task AnAssignmentShouldNeedASeriesOfTheSameServiceAndAnOpenContract()
    {
        var setup = await ContractFlow.ArrangeAsync("CSV-RULE");
        var priced = await PriceAsync(setup);
        var draft = await ContractFlow.DraftAsync(setup, withDeposit: false);

        using (
            var noSeries = await AssignAsync(
                setup.Manager,
                setup,
                draft.ContractId,
                priced.ServiceId,
                "2026-03",
                "series"
            )
        )
        {
            await ProblemAsync(noSeries, HttpStatusCode.BadRequest, "validation_failed");
        }
        using (
            var foreign = await AssignAsync(
                setup.Manager,
                setup,
                draft.ContractId,
                priced.ServiceId,
                "2026-03",
                "series",
                Guid.NewGuid()
            )
        )
        {
            await ProblemAsync(foreign, HttpStatusCode.NotFound, "resource_not_found");
        }
        using (
            var cashier = await AssignAsync(
                setup.Cashier,
                setup,
                draft.ContractId,
                priced.ServiceId,
                "2026-03",
                "not_applicable"
            )
        )
        {
            cashier.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }
        using (
            var cancel = await ContractFlow.SendAsync(
                setup.Manager,
                HttpMethod.Post,
                setup,
                $"/{draft.ContractId:D}/cancel",
                new { reason = "Khách đổi ý", version = draft.Version }
            )
        )
        {
            cancel.StatusCode.ShouldBe(HttpStatusCode.OK, await cancel.Content.ReadAsStringAsync());
        }
        using var closed = await AssignAsync(
            setup.Manager,
            setup,
            draft.ContractId,
            priced.ServiceId,
            "2026-03",
            "not_applicable"
        );
        await ProblemAsync(closed, HttpStatusCode.Conflict, "lifecycle_conflict");
    }
}
