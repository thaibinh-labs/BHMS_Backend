using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Reports.Common;
using BHMS_Backend.Domain.Payments;

namespace BHMS_Backend.Application.Reports.Financial;

/// <summary>A Payment with what is left of it after allocations and refunds.</summary>
internal sealed class PaymentBalance
{
    public required Payment Payment { get; init; }
    public required long Net { get; init; }
}

internal static class PaymentBalances
{
    /// <summary>
    /// The Payments with their remainder. Allocations and refunds are grouped once per Payment and
    /// joined, not summed per row. A narrow scope reads only the allocations of its own Payments; a
    /// global one reads the table once, which is cheaper than joining it back to every Payment.
    /// </summary>
    internal static IQueryable<PaymentBalance> Of(
        IApplicationDbContext context,
        ReportScope scope,
        IQueryable<Payment> payments
    )
    {
        var allocations = context.PaymentAllocations.AsQueryable();
        var refunds = context.PaymentRefunds.AsQueryable();
        if (!scope.IsGlobal)
        {
            allocations = allocations.Where(allocation =>
                payments.Select(payment => payment.Id).Contains(allocation.PaymentId)
            );
            refunds = refunds.Where(refund =>
                payments.Select(payment => payment.Id).Contains(refund.PaymentId)
            );
        }
        var allocated = allocations
            .GroupBy(allocation => allocation.PaymentId)
            .Select(group => new { PaymentId = group.Key, Sum = group.Sum(item => item.Amount) });
        var refunded = refunds
            .GroupBy(refund => refund.PaymentId)
            .Select(group => new { PaymentId = group.Key, Sum = group.Sum(item => item.Amount) });
        return from payment in payments
            join allocation in allocated on payment.Id equals allocation.PaymentId into allocated1
            from allocation in allocated1.DefaultIfEmpty()
            join refund in refunded on payment.Id equals refund.PaymentId into refunded1
            from refund in refunded1.DefaultIfEmpty()
            select new PaymentBalance
            {
                Payment = payment,
                Net = payment.Amount - ((long?)allocation.Sum ?? 0) - ((long?)refund.Sum ?? 0),
            };
    }
}
