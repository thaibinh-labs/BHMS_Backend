using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Invoices.Auditing;
using BHMS_Backend.Domain.Invoices;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Invoices.Commands.SaveInvoiceDraft;

public sealed class SaveInvoiceDraftCommandHandler(
    IApplicationDbContext context,
    IAuditScope audit,
    TimeProvider timeProvider
) : IRequestHandler<SaveInvoiceDraftCommand, Result<InvoiceChangedDto>>
{
    public async Task<Result<InvoiceChangedDto>> Handle(
        SaveInvoiceDraftCommand request,
        CancellationToken cancellationToken
    )
    {
        var loaded = await context.Invoices.FindInPropertyAsync(
            request.PropertyId,
            request.InvoiceId,
            cancellationToken
        );
        if (loaded.IsFailure)
        {
            return Result<InvoiceChangedDto>.Failure(loaded.Error);
        }
        var invoice = loaded.Value;
        if (invoice.Version != request.Version)
        {
            return Result<InvoiceChangedDto>.Failure(InvoiceErrors.Concurrency());
        }
        if (invoice.Status != InvoiceStatus.Draft)
        {
            return Result<InvoiceChangedDto>.Failure(InvoiceErrors.NotDraft());
        }
        var manual = request
            .Lines.Select(line =>
                InvoiceLine.Manual(
                    InvoiceValues.ParseLineKind(line.Kind),
                    invoice.Month,
                    line.Description,
                    line.Amount,
                    line.Reason
                )
            )
            .ToList();
        if (invoice.TotalWith(manual) < 0)
        {
            return Result<InvoiceChangedDto>.Failure(InvoiceErrors.TotalNegative());
        }
        if (
            invoice.Save(request.DueDate, request.Note, manual, timeProvider.GetUtcNow())
            != LifecycleTransitionOutcome.Succeeded
        )
        {
            return Result<InvoiceChangedDto>.Failure(InvoiceErrors.NotDraft());
        }
        context.SetOriginalVersion(invoice, request.Version);
        audit.Resource(invoice.Id, invoice.Code ?? invoice.ContractCode);
        audit.Change(InvoiceAuditDefinitions.Total.Change(null, invoice.Total.ToString()));
        await context.SaveChangesAsync(cancellationToken);
        return Result<InvoiceChangedDto>.Success(new(invoice.Id, invoice.Version));
    }
}
