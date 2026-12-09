using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Domain.Billing;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Invoices;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Invoices;

/// <summary>What making a settlement invoice changed around the new draft.</summary>
internal sealed record SettlementStats(
    int CancelledDrafts,
    long ReducedAmount,
    int ReversedAllocations
);

/// <summary>
/// The steps that come before a settlement invoice: leftover drafts of the Contract are
/// cancelled so their sources are free, and the prepaid amounts already invoiced for days after
/// the Contract ended are taken off the issued invoices by a system adjustment.
/// </summary>
internal static class MoveOutSettlement
{
    private const string ReductionDescription = "Move-out reduction";
    private const string ReductionReason = "Prepaid days after the Contract ended";
    private const string CancelReason = "Replaced by the settlement invoice";
    private const string ReverseReason =
        "Allocation above the invoice after the move-out reduction";

    internal static async Task<SettlementStats> PrepareAsync(
        IApplicationDbContext context,
        Contract contract,
        ChargeContract chargeContract,
        BillingPolicies policies,
        HashSet<string> takenKeys,
        Guid? actorId,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        var invoices = await context
            .Invoices.Include(invoice => invoice.Lines)
            .Where(invoice =>
                invoice.ContractId == contract.Id
                && invoice.Status != InvoiceStatus.Cancelled
                && !invoice.IsSettlement
            )
            .ToListAsync(cancellationToken);
        var cancelled = 0;
        foreach (var draft in invoices.Where(invoice => invoice.Status == InvoiceStatus.Draft))
        {
            draft.CancelDraft(CancelReason, actorId, now);
            foreach (var line in draft.Lines.Where(line => line.SourceKey is not null))
            {
                takenKeys.Remove(line.SourceKey!);
            }
            cancelled++;
        }

        var issued = invoices.Where(invoice => invoice.Status == InvoiceStatus.Issued).ToList();
        if (issued.Count == 0)
        {
            return new(cancelled, 0, 0);
        }
        var ids = issued.Select(invoice => invoice.Id).ToArray();
        var allocatedBy = await InvoiceBalances.AllocatedAsync(context, ids, cancellationToken);
        var reducedBefore = await context
            .InvoiceAdjustments.Where(adjustment =>
                ids.Contains(adjustment.InvoiceId) && adjustment.IsMoveOutReduction
            )
            .GroupBy(adjustment => adjustment.InvoiceId)
            .Select(group => new { group.Key, Sum = group.Sum(adjustment => adjustment.Amount) })
            .ToDictionaryAsync(row => row.Key, row => row.Sum, cancellationToken);

        long reduced = 0;
        var reversed = 0;
        foreach (var invoice in issued)
        {
            // The total never goes below zero, so what is left to take off is capped by it.
            var due = Math.Min(
                Reduction(invoice, contract, chargeContract, policies)
                    + reducedBefore.GetValueOrDefault(invoice.Id),
                invoice.AdjustedTotal
            );
            if (due <= 0)
            {
                continue;
            }
            var (allocated, undone) = await ReverseExcessAsync(
                context,
                invoice.Id,
                allocatedBy.GetValueOrDefault(invoice.Id),
                invoice.AdjustedTotal - due,
                now,
                cancellationToken
            );
            reversed += undone;
            context.InvoiceAdjustments.Add(
                invoice.ReduceForMoveOut(
                    -due,
                    ReductionDescription,
                    ReductionReason,
                    allocated,
                    actorId,
                    now
                )
            );
            reduced += due;
        }
        return new(cancelled, reduced, reversed);
    }

    /// <summary>
    /// What the invoice's prepaid lines are worth beyond the days up to the end of the
    /// Contract. An earlier run's reduction is taken off by the caller.
    /// </summary>
    private static long Reduction(
        Invoice invoice,
        Contract contract,
        ChargeContract chargeContract,
        BillingPolicies policies
    )
    {
        long reduction = 0;
        var prepaid = invoice
            .Lines.Where(line =>
                line.Kind is InvoiceLineKind.Rent or InvoiceLineKind.PrepaidService
            )
            .ToList();
        foreach (var month in prepaid.Select(line => line.Month).Distinct())
        {
            var recomputed = new List<InvoiceLine>();
            var missing = new List<string>();
            InvoiceDraftBuilder.AddMonth(
                recomputed,
                missing,
                month,
                contract,
                chargeContract,
                policies,
                []
            );
            if (missing.Count > 0)
            {
                continue;
            }
            foreach (var line in prepaid.Where(line => line.Month == month))
            {
                var shortened = recomputed.SingleOrDefault(other =>
                    other.SourceKey == line.SourceKey
                );
                reduction += Math.Max(0, line.Amount - (shortened?.Amount ?? 0));
            }
        }
        return reduction;
    }

    /// <summary>
    /// Reverses the newest allocations of an invoice until what is allocated fits the new
    /// total, re-allocating the part still owed; only the excess returns to the payments'
    /// unallocated amount.
    /// </summary>
    private static async Task<(long Allocated, int Reversed)> ReverseExcessAsync(
        IApplicationDbContext context,
        Guid invoiceId,
        long allocated,
        long target,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        var reversed = 0;
        if (allocated <= target)
        {
            return (allocated, reversed);
        }
        var paymentIds = await context
            .PaymentAllocations.Where(allocation => allocation.InvoiceId == invoiceId)
            .Select(allocation => allocation.PaymentId)
            .Distinct()
            .ToListAsync(cancellationToken);
        var payments = await context
            .Payments.Include(payment => payment.Allocations)
            .Include(payment => payment.Refunds)
            .Where(payment => paymentIds.Contains(payment.Id))
            .ToListAsync(cancellationToken);
        var active = payments
            .SelectMany(payment =>
                payment
                    .ActiveAllocations.Where(allocation => allocation.InvoiceId == invoiceId)
                    .Select(allocation => (Payment: payment, Allocation: allocation))
            )
            .OrderByDescending(row => row.Allocation.CreatedAt)
            .ToList();
        foreach (var (payment, row) in active)
        {
            if (allocated <= target)
            {
                break;
            }
            if (
                payment.ReverseAllocation(row.Id, ReverseReason, now, out var reversal)
                != LifecycleTransitionOutcome.Succeeded
            )
            {
                continue;
            }
            context.PaymentAllocations.Add(reversal!);
            allocated -= row.Amount;
            reversed++;
            // Only the excess goes back to the payment; the rest stays on the invoice.
            var kept = Math.Min(target - allocated, row.Amount);
            if (kept > 0)
            {
                context.PaymentAllocations.Add(payment.Allocate(invoiceId, kept, now));
                allocated += kept;
            }
        }
        return (allocated, reversed);
    }
}
