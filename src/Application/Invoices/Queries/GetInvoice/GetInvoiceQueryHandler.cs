using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Invoices;

namespace BHMS_Backend.Application.Invoices.Queries.GetInvoice;

public sealed class GetInvoiceQueryHandler(IApplicationDbContext context, TimeProvider timeProvider)
    : IRequestHandler<GetInvoiceQuery, Result<InvoiceDto>>
{
    public async Task<Result<InvoiceDto>> Handle(
        GetInvoiceQuery request,
        CancellationToken cancellationToken
    )
    {
        var invoice = await context
            .Invoices.AsNoTracking()
            .Include(candidate => candidate.Lines)
            .SingleOrDefaultAsync(
                candidate =>
                    candidate.Id == request.InvoiceId && candidate.PropertyId == request.PropertyId,
                cancellationToken
            );
        if (invoice is null)
        {
            return Result<InvoiceDto>.Failure(InvoiceErrors.NotFound(request.InvoiceId));
        }
        var warnings =
            invoice.Status == InvoiceStatus.Draft
                ? await UnfinalizedMonthsAsync(invoice, cancellationToken)
                : [];
        var paid =
            invoice.Status == InvoiceStatus.Issued
                ? (
                    await InvoiceBalances.AllocatedAsync(context, [invoice.Id], cancellationToken)
                ).GetValueOrDefault(invoice.Id)
                : 0;
        var adjustments = await context
            .InvoiceAdjustments.AsNoTracking()
            .Where(adjustment => adjustment.InvoiceId == invoice.Id)
            .OrderBy(adjustment => adjustment.CreatedAt)
            .Select(adjustment => new InvoiceAdjustmentDto(
                adjustment.Id,
                adjustment.Amount,
                adjustment.Description,
                adjustment.Reason,
                adjustment.CreatedAt
            ))
            .ToListAsync(cancellationToken);
        var allocations = await context
            .PaymentAllocations.AsNoTracking()
            .Where(allocation => allocation.InvoiceId == invoice.Id)
            .OrderBy(allocation => allocation.CreatedAt)
            .Select(allocation => new InvoiceAllocationDto(
                allocation.Id,
                allocation.PaymentId,
                context
                    .Payments.Where(payment => payment.Id == allocation.PaymentId)
                    .Select(payment => payment.Code)
                    .Single(),
                allocation.Amount,
                allocation.ReversesAllocationId,
                context.PaymentAllocations.Any(reversal =>
                    reversal.ReversesAllocationId == allocation.Id
                ),
                allocation.Reason,
                allocation.CreatedAt
            ))
            .ToListAsync(cancellationToken);
        return Result<InvoiceDto>.Success(
            invoice.ToDto(
                warnings,
                adjustments,
                allocations,
                paid,
                BusinessCalendar.Today(timeProvider.GetUtcNow())
            )
        );
    }

    /// <summary>
    /// Earlier periods the Contract took part in whose charges are not final yet: arrears
    /// charges for them may still appear on a later invoice.
    /// </summary>
    private async Task<IReadOnlyList<InvoiceWarningDto>> UnfinalizedMonthsAsync(
        Invoice invoice,
        CancellationToken cancellationToken
    )
    {
        var contract = await context
            .Contracts.AsNoTracking()
            .Where(candidate => candidate.Id == invoice.ContractId)
            .Select(candidate => new { candidate.StartDate, candidate.ActualEndDate })
            .SingleAsync(cancellationToken);
        var months = await context
            .BillingPeriods.AsNoTracking()
            .Where(period =>
                period.PropertyId == invoice.PropertyId
                && period.StartDate < invoice.Month
                && period.EndDate >= contract.StartDate
                && (contract.ActualEndDate == null || contract.ActualEndDate > period.StartDate)
                && !context.ContractChargeFinalizations.Any(finalization =>
                    finalization.BillingPeriodId == period.Id
                    && finalization.ContractId == invoice.ContractId
                )
            )
            .OrderBy(period => period.StartDate)
            .Select(period => period.StartDate)
            .ToListAsync(cancellationToken);
        return
        [
            .. months.Select(start => new InvoiceWarningDto(
                "charges_not_finalized",
                InvoiceValues.MonthCode(start)
            )),
        ];
    }
}
