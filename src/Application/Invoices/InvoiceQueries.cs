using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Invoices;

namespace BHMS_Backend.Application.Invoices;

/// <summary>Loads an invoice tracked with its lines, found only under the route Property.</summary>
internal static class InvoiceQueries
{
    internal static async Task<Result<Invoice>> FindInPropertyAsync(
        this IQueryable<Invoice> invoices,
        Guid propertyId,
        Guid invoiceId,
        CancellationToken cancellationToken
    )
    {
        var invoice = await invoices
            .Include(candidate => candidate.Lines)
            .SingleOrDefaultAsync(
                candidate => candidate.Id == invoiceId && candidate.PropertyId == propertyId,
                cancellationToken
            );
        return invoice is null
            ? Result<Invoice>.Failure(InvoiceErrors.NotFound(invoiceId))
            : Result<Invoice>.Success(invoice);
    }
}
