using System.Net;
using System.Text.Json;
using BHMS_Backend.Application.FunctionalTests.Contracts;
using static BHMS_Backend.Application.FunctionalTests.Billing.BillingTestSupport;

namespace BHMS_Backend.Application.FunctionalTests.Billing;

public sealed class PaymentTests : TestBase
{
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

    [Test]
    public async Task DebtShouldBeFilteredByRoomAndByMinimumOutstanding()
    {
        var setup = await ContractFlow.ArrangeAsync("PAY-FILTER");
        var first = await IssuedAsync(setup, setup.RoomId, "Nguyễn Văn An", "Trần Thị Bình");
        var second = await IssuedAsync(
            setup,
            await ContractFlow.AddRoomAsync(setup.Property.Id, "P-303"),
            "Lê Văn Cường",
            "Phạm Thị Dung"
        );

        var byRoom = await DebtAsync(setup, new { roomCode = "p-303" });
        byRoom.GetArrayLength().ShouldBe(1);
        byRoom[0].GetProperty("invoiceId").GetGuid().ShouldBe(second.InvoiceId);

        var big = Math.Max(first.Total, second.Total);
        (await DebtAsync(setup, new { minOutstanding = big + 1 })).GetArrayLength().ShouldBe(0);
        (await DebtAsync(setup, new { minOutstanding = 1 })).GetArrayLength().ShouldBe(2);
        var totals = await SendAsync(
            setup.Cashier,
            HttpMethod.Post,
            $"{Base(setup)}/debt/totals",
            new { }
        );
        totals.GetProperty("outstanding").GetInt64().ShouldBe(first.Total + second.Total);
    }
}
