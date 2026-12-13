using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Domain.Invoices;

namespace BHMS_Backend.Application.Invoices;

/// <summary>An invoice with what it charges now and what has been allocated to it.</summary>
internal sealed class InvoiceBalance
{
    public required Invoice Invoice { get; init; }
    public required long Total { get; init; }
    public required long Paid { get; init; }
}

/// <summary>The one place that says what is owed on invoices and what has been paid.</summary>
internal static class InvoiceBalances
{
    /// <summary>
    /// The invoices with their balance. The total mirrors <see cref="Invoice.CurrentTotal"/> in
    /// SQL: the lines of a draft, the issued total plus adjustments afterwards.
    /// </summary>
    internal static IQueryable<InvoiceBalance> Of(
        IApplicationDbContext context,
        IQueryable<Invoice> invoices
    ) =>
        Join(
            invoices,
            context
                .PaymentAllocations.Where(allocation =>
                    invoices.Select(invoice => invoice.Id).Contains(allocation.InvoiceId)
                )
                .GroupBy(allocation => allocation.InvoiceId)
                .Select(group => new AllocationSum
                {
                    InvoiceId = group.Key,
                    Sum = group.Sum(item => item.Amount),
                })
        );

    /// <summary>
    /// The balances of a wide scan. Every allocation is grouped once and the sums are joined to the
    /// invoices, which reads the allocations a single time; <see cref="Of"/> narrows them to the
    /// invoices first, which pays off only for a handful of invoices.
    /// </summary>
    internal static IQueryable<InvoiceBalance> OfScan(
        IApplicationDbContext context,
        IQueryable<Invoice> invoices
    ) =>
        Join(
            invoices,
            context
                .PaymentAllocations.GroupBy(allocation => allocation.InvoiceId)
                .Select(group => new AllocationSum
                {
                    InvoiceId = group.Key,
                    Sum = group.Sum(item => item.Amount),
                })
        );

    private sealed class AllocationSum
    {
        public required Guid InvoiceId { get; init; }
        public required long Sum { get; init; }
    }

    // Grouped once and joined, so a scan of many invoices is not a sum per invoice.
    private static IQueryable<InvoiceBalance> Join(
        IQueryable<Invoice> invoices,
        IQueryable<AllocationSum> allocated
    ) =>
        from invoice in invoices
        join allocation in allocated on invoice.Id equals allocation.InvoiceId into joined
        from paid in joined.DefaultIfEmpty()
        select new InvoiceBalance
        {
            Invoice = invoice,
            Total =
                invoice.OriginalTotal != null
                    ? invoice.OriginalTotal.Value + invoice.AdjustmentTotal
                    : invoice.Lines.Sum(line => line.Amount),
            Paid = (long?)paid.Sum ?? 0,
        };

    /// <summary>What the Contract still owes on its other issued invoices.</summary>
    internal static async Task<long> OutstandingOfAsync(
        IApplicationDbContext context,
        Guid contractId,
        Guid excludeInvoiceId,
        CancellationToken cancellationToken
    ) =>
        await Of(
                context,
                context.Invoices.Where(invoice =>
                    invoice.ContractId == contractId
                    && invoice.Id != excludeInvoiceId
                    && invoice.Status == InvoiceStatus.Issued
                )
            )
            .SumAsync(balance => balance.Total - balance.Paid, cancellationToken);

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
