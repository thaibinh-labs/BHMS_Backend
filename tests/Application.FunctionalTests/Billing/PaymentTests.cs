using System.Net;
using System.Text.Json;
using BHMS_Backend.Application.FunctionalTests.Contracts;
using BHMS_Backend.Application.FunctionalTests.Properties;
using static BHMS_Backend.Application.FunctionalTests.Billing.BillingTestSupport;
using static BHMS_Backend.Application.FunctionalTests.Tenants.TenantTestSupport;

namespace BHMS_Backend.Application.FunctionalTests.Billing;

public sealed class PaymentTests : TestBase
{
    private sealed record Issued(Guid ContractId, uint ContractVersion, Guid InvoiceId, long Total);

    private static string Base(ContractFlow.Setup setup) =>
        $"/api/v1/properties/{setup.Property.Id:D}";

    private static async Task<JsonElement> SendAsync(
        string token,
        HttpMethod method,
        string route,
        object? body,
        HttpStatusCode expected = HttpStatusCode.OK
    )
    {
        using var response = await HierarchyTestSupport.SendAsync(token, method, route, body);
        return await ReadAsync(response, expected);
    }

    /// <summary>An active Contract on its own Room with its issued invoice of the current month.</summary>
    private static async Task<Issued> IssuedAsync(
        ContractFlow.Setup setup,
        Guid roomId,
        string holder,
        string roommate
    )
    {
        var pending = await ContractFlow.PendingAsync(setup, roomId, holder, roommate);
        var active = await ContractFlow.ActiveAsync(setup, pending, ContractFlow.Start);
        using var generated = await CreateAsync(
            setup.Manager,
            setup.Property.Id,
            new
            {
                month = ContractFlow.Today.ToString("yyyy-MM"),
                contractIds = new[] { active.ContractId },
            },
            route: $"{Base(setup)}/invoices/drafts"
        );
        var result = (await ReadAsync(generated, HttpStatusCode.OK)).GetProperty("results")[0];
        var invoiceId = result.GetProperty("invoiceId").GetGuid();
        await SendAsync(
            setup.Manager,
            HttpMethod.Post,
            $"{Base(setup)}/invoices/{invoiceId:D}/issue",
            new { version = result.GetProperty("version").GetUInt32() }
        );
        var detail = await SendAsync(
            setup.Manager,
            HttpMethod.Get,
            $"{Base(setup)}/invoices/{invoiceId:D}",
            null
        );
        return new(
            active.ContractId,
            active.Version,
            invoiceId,
            detail.GetProperty("total").GetInt64()
        );
    }

    private static Task<HttpResponseMessage> RecordAsync(
        string token,
        ContractFlow.Setup setup,
        Guid? contractId,
        long amount,
        params object[] allocations
    ) =>
        CreateAsync(
            token,
            setup.Property.Id,
            new
            {
                contractId,
                amount,
                paymentDate = ContractFlow.Today,
                method = "bank_transfer",
                reference = "FT-001",
                allocations,
            },
            route: $"{Base(setup)}/payments"
        );

    private static async Task<JsonElement> DebtAsync(ContractFlow.Setup setup, object filter) =>
        (
            await SendAsync(setup.Cashier, HttpMethod.Post, $"{Base(setup)}/debt/search", filter)
        ).GetProperty("items");

    [Test]
    public async Task APaymentShouldSettleInvoicesOfTwoContractsAndKeepTheRestUnallocated()
    {
        var setup = await ContractFlow.ArrangeAsync("PAY-SPLIT");
        var first = await IssuedAsync(setup, setup.RoomId, "Nguyễn Văn An", "Trần Thị Bình");
        var second = await IssuedAsync(
            setup,
            await ContractFlow.AddRoomAsync(setup.Property.Id, "P-202"),
            "Lê Văn Cường",
            "Phạm Thị Dung"
        );

        var part = second.Total / 2;
        using var recorded = await RecordAsync(
            setup.Cashier,
            setup,
            first.ContractId,
            first.Total + second.Total + 100_000,
            new { invoiceId = first.InvoiceId, amount = first.Total },
            new { invoiceId = second.InvoiceId, amount = part }
        );
        var paymentId = (await ReadAsync(recorded, HttpStatusCode.Created))
            .GetProperty("id")
            .GetGuid();

        var payment = await SendAsync(
            setup.Cashier,
            HttpMethod.Get,
            $"{Base(setup)}/payments/{paymentId:D}",
            null
        );
        payment.GetProperty("code").GetString().ShouldStartWith("PAY-");
        payment.GetProperty("unallocated").GetInt64().ShouldBe(second.Total - part + 100_000);
        var debt = await DebtAsync(setup, new { });
        var row = debt.EnumerateArray().Single();
        row.GetProperty("invoiceId").GetGuid().ShouldBe(second.InvoiceId);
        row.GetProperty("outstanding").GetInt64().ShouldBe(second.Total - part);
        row.GetProperty("settlementStatus").GetString().ShouldBe("partially_paid");
    }

    [Test]
    public async Task AnAllocationAboveTheOutstandingShouldBeRefusedWithNothingStored()
    {
        var setup = await ContractFlow.ArrangeAsync("PAY-OVER");
        var issued = await IssuedAsync(setup, setup.RoomId, "Nguyễn Văn An", "Trần Thị Bình");

        using var refused = await RecordAsync(
            setup.Cashier,
            setup,
            null,
            issued.Total + 1,
            new { invoiceId = issued.InvoiceId, amount = issued.Total + 1 }
        );
        await ReadAsync(refused, HttpStatusCode.BadRequest);

        var payments = await SendAsync(
            setup.Cashier,
            HttpMethod.Post,
            $"{Base(setup)}/payments/search",
            new { }
        );
        payments.GetProperty("items").GetArrayLength().ShouldBe(0);
        (await DebtAsync(setup, new { })).GetArrayLength().ShouldBe(1);
    }

    [Test]
    public async Task DebtShouldStayVisibleAfterClosureAndTheHeldDepositShouldNotReduceIt()
    {
        var setup = await ContractFlow.ArrangeAsync("PAY-CLOSE");
        var issued = await IssuedAsync(setup, setup.RoomId, "Nguyễn Văn An", "Trần Thị Bình");

        await SendAsync(
            setup.Manager,
            HttpMethod.Post,
            $"{ContractFlow.Route(setup.Property.Id)}/{issued.ContractId:D}/close",
            new
            {
                actualEndDate = ContractFlow.Today,
                roomTarget = "available",
                reason = "Hết thuê",
                version = await ContractFlow.CurrentVersionAsync(
                    setup.Manager,
                    setup,
                    issued.ContractId
                ),
            }
        );

        var row = (await DebtAsync(setup, new { contractId = issued.ContractId }))
            .EnumerateArray()
            .Single();
        row.GetProperty("outstanding").GetInt64().ShouldBe(issued.Total);
        using var contract = await ContractFlow.DetailAsync(
            setup.Manager,
            setup,
            issued.ContractId
        );
        contract.RootElement.GetProperty("status").GetString().ShouldBe("ended");
    }
}
