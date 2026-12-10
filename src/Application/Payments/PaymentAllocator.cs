using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Invoices;
using BHMS_Backend.Domain.Invoices;
using BHMS_Backend.Domain.Payments;

namespace BHMS_Backend.Application.Payments;

/// <summary>
/// Sets part of a payment against issued invoices of its Property. Touching each invoice makes
/// two payments allocated to the same invoice at once conflict instead of overpaying it.
/// </summary>
internal static class PaymentAllocator
{
    internal static async Task<Result> ApplyAsync(
        IApplicationDbContext context,
        Payment payment,
        IReadOnlyList<AllocationInput> inputs,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        if (inputs.Count == 0)
        {
            return Result.Success();
        }
        var ids = inputs.Select(input => input.InvoiceId).ToArray();
        if (ids.Distinct().Count() != ids.Length)
        {
            return Result.Failure(PaymentErrors.DuplicateInvoice());
        }
        if (!payment.CanTake(inputs.Sum(input => input.Amount)))
        {
            return Result.Failure(PaymentErrors.ExceedsPayment());
        }
        var invoices = await context
            .Invoices.Where(invoice =>
                invoice.PropertyId == payment.PropertyId
                && invoice.Status == InvoiceStatus.Issued
                && ids.Contains(invoice.Id)
            )
            .ToListAsync(cancellationToken);
        if (invoices.Count != ids.Length)
        {
            return Result.Failure(PaymentErrors.NotAllocatable());
        }
        var allocated = await InvoiceBalances.AllocatedAsync(context, ids, cancellationToken);
        var byId = invoices.ToDictionary(invoice => invoice.Id);
        foreach (var input in inputs)
        {
            var invoice = byId[input.InvoiceId];
            var paid = allocated.GetValueOrDefault(invoice.Id);
            if (input.Amount > InvoiceSettlement.Outstanding(invoice.AdjustedTotal, paid))
            {
                return Result.Failure(PaymentErrors.ExceedsOutstanding());
            }
            context.PaymentAllocations.Add(payment.Allocate(invoice.Id, input.Amount, now));
            invoice.NoteSettlement(now);
        }
        return Result.Success();
    }

    /// <summary>
    /// Touches the invoices a correction changed the balance of, so a concurrent writer to
    /// any of them conflicts.
    /// </summary>
    internal static async Task TouchInvoicesAsync(
        IApplicationDbContext context,
        IEnumerable<PaymentAllocation> allocations,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        var ids = allocations.Select(allocation => allocation.InvoiceId).Distinct().ToArray();
        var invoices = await context
            .Invoices.Where(invoice => ids.Contains(invoice.Id))
            .ToListAsync(cancellationToken);
        foreach (var invoice in invoices)
        {
            invoice.NoteSettlement(now);
        }
    }
}
