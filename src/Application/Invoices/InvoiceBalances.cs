using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Domain.Invoices;

namespace BHMS_Backend.Application.Invoices;

/// <summary>The one place that says what a Contract still owes on its issued invoices.</summary>
internal static class InvoiceBalances
{
    /// <summary>
    /// The total of the Contract's other issued invoices. Payments are not recorded yet, so
    /// nothing has been paid off.
    /// </summary>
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
            .SumAsync(invoice => invoice.OriginalTotal ?? 0, cancellationToken);
}
