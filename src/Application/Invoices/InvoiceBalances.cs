using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Domain.Invoices;

namespace BHMS_Backend.Application.Invoices;

/// <summary>The one place that says what is owed on issued invoices and what has been paid.</summary>
internal static class InvoiceBalances
{
    /// <summary>What the Contract still owes on its other issued invoices.</summary>
    internal static async Task<long> OutstandingOfAsync(
        IApplicationDbContext context,
        Guid contractId,
        Guid excludeInvoiceId,
        CancellationToken cancellationToken
    ) =>
        await context
            .Invoices.Where(invoice =>
                invoice.ContractId == contractId
                && invoice.Id != excludeInvoiceId
                && invoice.Status == InvoiceStatus.Issued
            )
            .SumAsync(
                invoice =>
                    (invoice.OriginalTotal ?? 0)
                    + invoice.AdjustmentTotal
                    - (
                        context
                            .PaymentAllocations.Where(allocation =>
                                allocation.InvoiceId == invoice.Id
                            )
                            .Sum(allocation => (long?)allocation.Amount)
                        ?? 0
                    ),
                cancellationToken
            );

    /// <summary>The amount allocated so far to each of the invoices.</summary>
    internal static async Task<Dictionary<Guid, long>> AllocatedAsync(
        IApplicationDbContext context,
        Guid[] invoiceIds,
        CancellationToken cancellationToken
    ) =>
        await context
            .PaymentAllocations.Where(allocation => invoiceIds.Contains(allocation.InvoiceId))
            .GroupBy(allocation => allocation.InvoiceId)
            .Select(group => new { group.Key, Sum = group.Sum(allocation => allocation.Amount) })
            .ToDictionaryAsync(row => row.Key, row => row.Sum, cancellationToken);
}
