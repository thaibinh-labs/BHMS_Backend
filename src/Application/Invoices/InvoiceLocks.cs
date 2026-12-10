using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Domain.Invoices;

namespace BHMS_Backend.Application.Invoices;

/// <summary>
/// What issued invoices fix: a prepaid line keeps the series, version and month it was billed
/// with, so prices and assignments of those months stop changing, as they do for finalized charges.
/// </summary>
internal static class InvoiceLocks
{
    private static IQueryable<InvoiceLine> IssuedPrepaid(IApplicationDbContext context) =>
        context.InvoiceLines.Where(line =>
            line.Kind == InvoiceLineKind.PrepaidService
            && context.Invoices.Any(invoice =>
                invoice.Id == line.InvoiceId && invoice.Status == InvoiceStatus.Issued
            )
        );

    /// <summary>The latest month from the given one on that an issued invoice billed with the series.</summary>
    internal static async Task<DateOnly?> SeriesLockedFromAsync(
        IApplicationDbContext context,
        Guid seriesId,
        DateOnly month,
        CancellationToken cancellationToken
    ) =>
        await IssuedPrepaid(context)
            .Where(line => line.SeriesId == seriesId && line.Month >= month)
            .MaxAsync(line => (DateOnly?)line.Month, cancellationToken);

    /// <summary>The latest month from the given one on that an issued invoice billed to the Contract.</summary>
    internal static async Task<DateOnly?> ContractLockedFromAsync(
        IApplicationDbContext context,
        Guid contractId,
        DateOnly month,
        CancellationToken cancellationToken
    ) =>
        await IssuedPrepaid(context)
            .Where(line =>
                line.Month >= month
                && context.Invoices.Any(invoice =>
                    invoice.Id == line.InvoiceId && invoice.ContractId == contractId
                )
            )
            .MaxAsync(line => (DateOnly?)line.Month, cancellationToken);

    /// <summary>The later of two optional lock months.</summary>
    internal static DateOnly? Later(DateOnly? first, DateOnly? second) =>
        first is { } a && second is { } b ? (a > b ? a : b) : first ?? second;

    internal static Task<bool> VersionIssuedAsync(
        IApplicationDbContext context,
        Guid versionId,
        CancellationToken cancellationToken
    ) =>
        IssuedPrepaid(context)
            .AnyAsync(line => line.PolicyVersionId == versionId, cancellationToken);
}
