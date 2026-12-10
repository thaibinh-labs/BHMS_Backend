using System.Net;
using System.Text.Json;
using BHMS_Backend.Application.FunctionalTests.Contracts;
using static BHMS_Backend.Application.FunctionalTests.Billing.BillingTestSupport;
using static BHMS_Backend.Application.FunctionalTests.Tenants.TenantTestSupport;

namespace BHMS_Backend.Application.FunctionalTests.Billing;

public sealed class SettlementTests : TestBase
{
    private static async Task CloseAsync(ContractFlow.Setup setup, Guid contractId) =>
        await SendAsync(
            setup.Manager,
            HttpMethod.Post,
            $"{ContractFlow.Route(setup.Property.Id)}/{contractId:D}/close",
            new
            {
                actualEndDate = ContractFlow.Today,
                roomTarget = "available",
                reason = "Hết thuê",
                version = await ContractFlow.CurrentVersionAsync(setup.Manager, setup, contractId),
            }
        );

    private static async Task<JsonElement> SettleAsync(
        ContractFlow.Setup setup,
        Guid contractId,
        HttpStatusCode expected = HttpStatusCode.OK
    )
    {
        using var response = await CreateAsync(
            setup.Manager,
            setup.Property.Id,
            new { contractId },
            route: $"{Base(setup)}/invoices/settlement"
        );
        return await ReadAsync(response, expected);
    }

    private static Task<JsonElement> GetAsync(ContractFlow.Setup setup, string route) =>
        SendAsync(setup.Manager, HttpMethod.Get, $"{Base(setup)}/{route}", null);

    [Test]
    public async Task MoveOutAfterPayingShouldReduceTheInvoiceAndFreeOnlyTheExcess()
    {
        var setup = await ContractFlow.ArrangeAsync("SET-PAID");
        var issued = await IssuedAsync(setup, setup.RoomId, "Nguyễn Văn An", "Trần Thị Bình");
        using var recorded = await RecordAsync(
            setup.Cashier,
            setup,
            null,
            issued.Total,
            new { invoiceId = issued.InvoiceId, amount = issued.Total }
        );
        var paymentId = (await ReadAsync(recorded, HttpStatusCode.Created))
            .GetProperty("id")
            .GetGuid();
        await SettleAsync(setup, issued.ContractId, HttpStatusCode.Conflict);
        await CloseAsync(setup, issued.ContractId);

        var settled = await SettleAsync(setup, issued.ContractId);

        // Everything up to the end date is already invoiced, so no settlement invoice is made.
        settled.GetProperty("invoiceId").ValueKind.ShouldBe(JsonValueKind.Null);
        var reduced = settled.GetProperty("reducedAmount").GetInt64();
        reduced.ShouldBeGreaterThan(0);
        settled.GetProperty("reversedAllocations").GetInt32().ShouldBe(1);
        var invoice = await GetAsync(setup, $"invoices/{issued.InvoiceId:D}");
        invoice.GetProperty("total").GetInt64().ShouldBe(issued.Total - reduced);
        invoice.GetProperty("outstanding").GetInt64().ShouldBe(0);
        invoice.GetProperty("settlementStatus").GetString().ShouldBe("paid");
        invoice.GetProperty("adjustments").GetArrayLength().ShouldBe(1);
        (await GetAsync(setup, $"payments/{paymentId:D}"))
            .GetProperty("unallocated")
            .GetInt64()
            .ShouldBe(reduced);

        var again = await SettleAsync(setup, issued.ContractId);
        again.GetProperty("reducedAmount").GetInt64().ShouldBe(0);
        again.GetProperty("reversedAllocations").GetInt32().ShouldBe(0);
    }

    [Test]
    public async Task MoveOutBeforeIssuingShouldCancelTheDraftAndInvoiceTheDaysUpToTheEnd()
    {
        var setup = await ContractFlow.ArrangeAsync("SET-DRAFT");
        var pending = await ContractFlow.PendingAsync(
            setup,
            setup.RoomId,
            "Nguyễn Văn An",
            "Trần Thị Bình"
        );
        var active = await ContractFlow.ActiveAsync(setup, pending, ContractFlow.Start);
        using (
            var generated = await CreateAsync(
                setup.Manager,
                setup.Property.Id,
                new
                {
                    month = ContractFlow.Today.ToString("yyyy-MM"),
                    contractIds = new[] { active.ContractId },
                },
                route: $"{Base(setup)}/invoices/drafts"
            )
        )
        {
            await ReadAsync(generated, HttpStatusCode.OK);
        }
        await CloseAsync(setup, active.ContractId);

        var settled = await SettleAsync(setup, active.ContractId);

        settled.GetProperty("cancelledDrafts").GetInt32().ShouldBe(1);
        settled.GetProperty("reducedAmount").GetInt64().ShouldBe(0);
        var invoice = await GetAsync(
            setup,
            $"invoices/{settled.GetProperty("invoiceId").GetGuid():D}"
        );
        invoice.GetProperty("isSettlement").GetBoolean().ShouldBeTrue();
        invoice.GetProperty("status").GetString().ShouldBe("draft");
        invoice.GetProperty("adjustments").GetArrayLength().ShouldBe(0);
        invoice
            .GetProperty("lines")
            .EnumerateArray()
            .ShouldContain(line => line.GetProperty("kind").GetString() == "rent");
        await SettleAsync(setup, active.ContractId, HttpStatusCode.Conflict);
    }
}
