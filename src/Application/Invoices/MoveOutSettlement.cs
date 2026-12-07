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
        IReadOnlyList<ServiceDefinition> services,
        IReadOnlyList<ServicePolicySeries> series,
        IReadOnlyList<ServicePolicyVersion> versions,
        IReadOnlyList<ContractServiceAssignment> assignments,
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

        long reduced = 0;
        var reversed = 0;
        foreach (var invoice in invoices.Where(invoice => invoice.Status == InvoiceStatus.Issued))
        {
            var due = await ReductionAsync(
                context,
                invoice,
                contract,
                chargeContract,
                services,
                series,
                versions,
                assignments,
                cancellationToken
            );
            if (due <= 0)
            {
                continue;
            }
            var allocated = (
                await InvoiceBalances.AllocatedAsync(context, [invoice.Id], cancellationToken)
            ).GetValueOrDefault(invoice.Id);
            var target = invoice.AdjustedTotal - due;
            (allocated, var undone) = await ReverseExcessAsync(
                context,
                invoice.Id,
                allocated,
                target,
                now,
                cancellationToken
            );
            reversed += undone;
            invoice.Adjust(
                -due,
                ReductionDescription,
                ReductionReason,
                allocated,
                actorId,
                now,
                out var adjustment,
                moveOutReduction: true
            );
            context.InvoiceAdjustments.Add(adjustment!);
            reduced += due;
        }
        return new(cancelled, reduced, reversed);
    }

    /// <summary>
    /// What is still to be taken off the invoice: its prepaid lines less what they would be for
    /// the days up to the end of the Contract, less what an earlier run already took off.
    /// </summary>
    private static async Task<long> ReductionAsync(
        IApplicationDbContext context,
        Invoice invoice,
        Contract contract,
        ChargeContract chargeContract,
        IReadOnlyList<ServiceDefinition> services,
        IReadOnlyList<ServicePolicySeries> series,
        IReadOnlyList<ServicePolicyVersion> versions,
        IReadOnlyList<ContractServiceAssignment> assignments,
        CancellationToken cancellationToken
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
            var again = new List<InvoiceLine>();
            var missing = new List<string>();
            InvoiceDraftBuilder.AddMonth(
                again,
                missing,
                month,
                contract,
                chargeContract,
                services,
                series,
                versions,
                assignments,
                []
            );
            if (missing.Count > 0)
            {
                continue;
            }
            foreach (var line in prepaid.Where(line => line.Month == month))
            {
                var now = again.SingleOrDefault(other => other.SourceKey == line.SourceKey);
                reduction += Math.Max(0, line.Amount - (now?.Amount ?? 0));
            }
        }
        var already = await context
            .InvoiceAdjustments.Where(adjustment =>
                adjustment.InvoiceId == invoice.Id && adjustment.IsMoveOutReduction
            )
            .SumAsync(adjustment => (long?)adjustment.Amount, cancellationToken);
        return reduction + (already ?? 0);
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
        var rows = await context
            .PaymentAllocations.Where(allocation => allocation.InvoiceId == invoiceId)
            .ToListAsync(cancellationToken);
        var active = rows.Where(row =>
                row.Amount > 0 && rows.All(other => other.ReversesAllocationId != row.Id)
            )
            .OrderByDescending(row => row.CreatedAt)
            .ToList();
        foreach (var row in active)
        {
            if (allocated <= target)
            {
                break;
            }
            var payment = await context
                .Payments.Include(candidate => candidate.Allocations)
                .Include(candidate => candidate.Refunds)
                .SingleAsync(candidate => candidate.Id == row.PaymentId, cancellationToken);
            if (
                payment.ReverseAllocation(row.Id, ReverseReason, now, out var reversal)
                == LifecycleTransitionOutcome.Succeeded
            )
            {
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
        }
        return (allocated, reversed);
    }
}
