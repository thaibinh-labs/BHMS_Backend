using BHMS_Backend.Application.Billing.Messages;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Invoices.Auditing;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Invoices;

namespace BHMS_Backend.Application.Invoices.Commands.GenerateInvoiceDrafts;

public sealed class GenerateInvoiceDraftsCommandHandler(
    IApplicationDbContext context,
    IAuditScope audit,
    TimeProvider timeProvider
) : IRequestHandler<GenerateInvoiceDraftsCommand, Result<InvoiceDraftsDto>>
{
    public async Task<Result<InvoiceDraftsDto>> Handle(
        GenerateInvoiceDraftsCommand request,
        CancellationToken cancellationToken
    )
    {
        if (!InvoiceValues.TryParseMonth(request.Month, out var month))
        {
            return Result<InvoiceDraftsDto>.Failure(
                ApplicationErrors.Validation(InvoiceFields.Month, CommonMessages.ValueInvalid)
            );
        }
        var now = timeProvider.GetUtcNow();
        var today = BusinessCalendar.Today(now);
        // An invoice may be raised up to the calendar month after today.
        if (month > InvoiceValues.FirstOfMonth(today).AddMonths(1))
        {
            return Result<InvoiceDraftsDto>.Failure(
                ApplicationErrors.Validation(
                    InvoiceFields.Month,
                    BillingMessages.InvoiceMonthTooFar
                )
            );
        }
        var outcomes = await InvoiceDraftBuilder.BuildMonthlyAsync(
            context,
            request.PropertyId,
            month,
            [.. request.ContractIds.Distinct()],
            today,
            now,
            cancellationToken
        );
        var created = outcomes.Count(outcome => outcome.Invoice is not null);
        audit.Resource(request.PropertyId, request.Month);
        audit.Change([
            InvoiceAuditDefinitions.Month.Change(null, request.Month),
            InvoiceAuditDefinitions.DraftCount.Change(null, created),
        ]);
        await context.SaveChangesAsync(cancellationToken);
        return Result<InvoiceDraftsDto>.Success(
            new([
                .. outcomes.Select(outcome => new InvoiceDraftResultDto(
                    outcome.ContractId,
                    outcome.ContractCode,
                    outcome.Invoice?.Id,
                    outcome.Invoice?.Version,
                    outcome.Failure
                )),
            ])
        );
    }
}
