using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Reports.Common;

namespace BHMS_Backend.Application.Reports.Financial;

/// <summary>
/// Whether the records behind a drilldown changed after the time a client read its summary. A
/// change that moved a record out of the filter still counts, so the client is asked to refresh
/// whenever the total might have moved.
/// </summary>
internal static class SourceChanges
{
    internal static async Task<bool> PaymentsAsync(
        IApplicationDbContext context,
        ReportScope scope,
        DateTimeOffset since,
        CancellationToken cancellationToken
    ) =>
        await scope
            .Apply(context.Payments.AsNoTracking(), payment => payment.PropertyId)
            .AnyAsync(payment => payment.LastModified > since, cancellationToken);

    internal static async Task<bool> InvoicesAsync(
        IApplicationDbContext context,
        ReportScope scope,
        DateTimeOffset since,
        bool includeAllocations,
        CancellationToken cancellationToken
    )
    {
        var invoices = scope.Apply(context.Invoices.AsNoTracking(), invoice => invoice.PropertyId);
        if (await invoices.AnyAsync(invoice => invoice.LastModified > since, cancellationToken))
        {
            return true;
        }
        return includeAllocations
            && await context
                .PaymentAllocations.AsNoTracking()
                .Where(allocation => allocation.CreatedAt > since)
                .AnyAsync(
                    allocation =>
                        invoices.Select(invoice => invoice.Id).Contains(allocation.InvoiceId),
                    cancellationToken
                );
    }

    internal static async Task<bool> DepositsAsync(
        IApplicationDbContext context,
        ReportScope scope,
        DateTimeOffset since,
        CancellationToken cancellationToken
    )
    {
        var contracts = scope.Apply(
            context.Contracts.AsNoTracking(),
            contract => contract.PropertyId
        );
        return await context
            .ContractDeposits.AsNoTracking()
            .Where(deposit => deposit.LastModified > since)
            .AnyAsync(
                deposit => contracts.Select(contract => contract.Id).Contains(deposit.ContractId),
                cancellationToken
            );
    }
}
