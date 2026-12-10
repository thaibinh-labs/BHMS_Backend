using System.Net;
using System.Text.Json;
using BHMS_Backend.Application.FunctionalTests.Contracts;
using BHMS_Backend.Application.FunctionalTests.Properties;
using static BHMS_Backend.Application.FunctionalTests.Billing.BillingTestSupport;

namespace BHMS_Backend.Application.FunctionalTests.Billing;

public sealed class CorrectionTests : TestBase
{
    private static Task<JsonElement> InvoiceAsync(ContractFlow.Setup setup, Guid invoiceId) =>
        SendAsync(setup.Manager, HttpMethod.Get, $"{Base(setup)}/invoices/{invoiceId:D}", null);

    private static Task<JsonElement> PaymentAsync(ContractFlow.Setup setup, Guid paymentId) =>
        SendAsync(setup.Manager, HttpMethod.Get, $"{Base(setup)}/payments/{paymentId:D}", null);

    private static async Task<Guid> PaidAsync(
        ContractFlow.Setup setup,
        long amount,
        Guid invoiceId,
        long allocated
    )
    {
        using var recorded = await RecordAsync(
            setup.Cashier,
            setup,
            null,
            amount,
            new { invoiceId, amount = allocated }
        );
        return (await ReadAsync(recorded, HttpStatusCode.Created)).GetProperty("id").GetGuid();
    }

    [Test]
    public async Task OnlyTheOwnerShouldAdjustAndAnInvoiceWithAllocationsShouldNotBeCancelled()
    {
        var setup = await ContractFlow.ArrangeAsync("COR-INV");
        var owner = await HierarchyTestSupport.TokenAsync(setup.Owner);
        var unpaid = await IssuedAsync(setup, setup.RoomId, "Nguyễn Văn An", "Trần Thị Bình");
        var paid = await IssuedAsync(
            setup,
            await ContractFlow.AddRoomAsync(setup.Property.Id, "P-202"),
            "Lê Văn Cường",
            "Phạm Thị Dung"
        );
        await PaidAsync(setup, paid.Total, paid.InvoiceId, paid.Total);
        var decrease = new
        {
            amount = -(unpaid.Total / 2),
            description = "Giảm tiền phòng",
            reason = "Phòng hỏng điều hòa",
            version = (await InvoiceAsync(setup, unpaid.InvoiceId))
                .GetProperty("version")
                .GetUInt32(),
        };

        await SendAsync(
            setup.Manager,
            HttpMethod.Post,
            $"{Base(setup)}/invoices/{unpaid.InvoiceId:D}/adjustments",
            decrease,
            HttpStatusCode.Forbidden
        );
        await SendAsync(
            owner,
            HttpMethod.Post,
            $"{Base(setup)}/invoices/{unpaid.InvoiceId:D}/adjustments",
            decrease
        );
        var adjusted = await InvoiceAsync(setup, unpaid.InvoiceId);
        adjusted.GetProperty("outstanding").GetInt64().ShouldBe(unpaid.Total - unpaid.Total / 2);
        adjusted.GetProperty("adjustments").GetArrayLength().ShouldBe(1);

        var paidInvoice = await InvoiceAsync(setup, paid.InvoiceId);
        await SendAsync(
            owner,
            HttpMethod.Post,
            $"{Base(setup)}/invoices/{paid.InvoiceId:D}/cancel-issued",
            new { reason = "Lập sai", version = paidInvoice.GetProperty("version").GetUInt32() },
            HttpStatusCode.Conflict
        );
        (await InvoiceAsync(setup, paid.InvoiceId))
            .GetProperty("status")
            .GetString()
            .ShouldBe("issued");
    }

    [Test]
    public async Task ReversalRefundAndVoidShouldKeepHistoryAndRecomputeBalances()
    {
        var setup = await ContractFlow.ArrangeAsync("COR-PAY");
        var owner = await HierarchyTestSupport.TokenAsync(setup.Owner);
        var issued = await IssuedAsync(setup, setup.RoomId, "Nguyễn Văn An", "Trần Thị Bình");
        var paymentId = await PaidAsync(setup, issued.Total + 50, issued.InvoiceId, issued.Total);
        var payment = await PaymentAsync(setup, paymentId);
        var allocationId = payment.GetProperty("allocations")[0].GetProperty("id").GetGuid();

        await SendAsync(
            owner,
            HttpMethod.Post,
            $"{Base(setup)}/payments/{paymentId:D}/allocations/{allocationId:D}/reverse",
            new { reason = "Phân bổ nhầm", version = payment.GetProperty("version").GetUInt32() }
        );
        var reversedInvoice = await InvoiceAsync(setup, issued.InvoiceId);
        reversedInvoice.GetProperty("outstanding").GetInt64().ShouldBe(issued.Total);
        var history = reversedInvoice.GetProperty("allocations");
        history.GetArrayLength().ShouldBe(2);
        history[0].GetProperty("reversed").GetBoolean().ShouldBeTrue();
        history[0]
            .GetProperty("paymentCode")
            .GetString()
            .ShouldBe(payment.GetProperty("code").GetString());
        history[1].GetProperty("amount").GetInt64().ShouldBe(-issued.Total);
        history[1].GetProperty("reversesAllocationId").GetGuid().ShouldBe(allocationId);
        payment = await PaymentAsync(setup, paymentId);
        payment.GetProperty("unallocated").GetInt64().ShouldBe(issued.Total + 50);

        await SendAsync(
            owner,
            HttpMethod.Post,
            $"{Base(setup)}/payments/{paymentId:D}/refunds",
            new
            {
                amount = 50L,
                refundDate = ContractFlow.Today,
                method = "cash",
                reason = "Trả lại tiền thừa",
                version = payment.GetProperty("version").GetUInt32(),
            }
        );
        payment = await PaymentAsync(setup, paymentId);
        payment.GetProperty("status").GetString().ShouldBe("partially_refunded");
        payment.GetProperty("allocations").GetArrayLength().ShouldBe(2);
        await SendAsync(
            owner,
            HttpMethod.Post,
            $"{Base(setup)}/payments/{paymentId:D}/void",
            new { reason = "Ghi sai", version = payment.GetProperty("version").GetUInt32() },
            HttpStatusCode.Conflict
        );

        var wrongId = await PaidAsync(setup, issued.Total, issued.InvoiceId, issued.Total);
        var wrong = await PaymentAsync(setup, wrongId);
        await SendAsync(
            owner,
            HttpMethod.Post,
            $"{Base(setup)}/payments/{wrongId:D}/void",
            new
            {
                reason = "Sai số tiền",
                version = wrong.GetProperty("version").GetUInt32(),
                replacement = new
                {
                    amount = issued.Total - 10,
                    paymentDate = ContractFlow.Today,
                    method = "cash",
                    allocations = new[]
                    {
                        new { invoiceId = issued.InvoiceId, amount = issued.Total - 10 },
                    },
                },
            }
        );
        wrong = await PaymentAsync(setup, wrongId);
        wrong.GetProperty("status").GetString().ShouldBe("voided");
        wrong.GetProperty("replacedByPaymentId").ValueKind.ShouldBe(JsonValueKind.String);
        (await InvoiceAsync(setup, issued.InvoiceId))
            .GetProperty("outstanding")
            .GetInt64()
            .ShouldBe(10);
    }

    [Test]
    public async Task AnAdjustmentBelowWhatIsAllocatedShouldBeRefusedAndLeaveTheInvoiceAlone()
    {
        var setup = await ContractFlow.ArrangeAsync("COR-LOW");
        var owner = await HierarchyTestSupport.TokenAsync(setup.Owner);
        var issued = await IssuedAsync(setup, setup.RoomId, "Nguyễn Văn An", "Trần Thị Bình");
        await PaidAsync(setup, issued.Total, issued.InvoiceId, issued.Total / 2);
        var invoice = await InvoiceAsync(setup, issued.InvoiceId);

        await SendAsync(
            owner,
            HttpMethod.Post,
            $"{Base(setup)}/invoices/{issued.InvoiceId:D}/adjustments",
            new
            {
                amount = -(issued.Total - issued.Total / 2 + 1),
                description = "Giảm quá mức",
                reason = "Thử",
                version = invoice.GetProperty("version").GetUInt32(),
            },
            HttpStatusCode.BadRequest
        );

        var after = await InvoiceAsync(setup, issued.InvoiceId);
        after.GetProperty("total").GetInt64().ShouldBe(issued.Total);
        after.GetProperty("adjustments").GetArrayLength().ShouldBe(0);
    }

    [Test]
    public async Task AnIssuedInvoiceWithoutPaymentsOrAdjustmentsShouldBeCancelledAndLeaveDebt()
    {
        var setup = await ContractFlow.ArrangeAsync("COR-CANCEL");
        var owner = await HierarchyTestSupport.TokenAsync(setup.Owner);
        var issued = await IssuedAsync(setup, setup.RoomId, "Nguyễn Văn An", "Trần Thị Bình");
        var invoice = await InvoiceAsync(setup, issued.InvoiceId);

        await SendAsync(
            owner,
            HttpMethod.Post,
            $"{Base(setup)}/invoices/{issued.InvoiceId:D}/cancel-issued",
            new { reason = "Lập sai", version = invoice.GetProperty("version").GetUInt32() }
        );

        (await InvoiceAsync(setup, issued.InvoiceId))
            .GetProperty("status")
            .GetString()
            .ShouldBe("cancelled");
        var debt = await SendAsync(
            setup.Cashier,
            HttpMethod.Post,
            $"{Base(setup)}/debt/search",
            new { }
        );
        debt.GetProperty("items").GetArrayLength().ShouldBe(0);
    }
}
