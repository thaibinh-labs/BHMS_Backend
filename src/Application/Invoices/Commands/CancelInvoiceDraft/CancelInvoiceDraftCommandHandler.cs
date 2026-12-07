using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Invoices.Commands.CancelInvoiceDraft;

public sealed class CancelInvoiceDraftCommandHandler(
    IApplicationDbContext context,
    IAuditScope audit,
    ICurrentAccess access,
    TimeProvider timeProvider
) : IRequestHandler<CancelInvoiceDraftCommand, Result<InvoiceChangedDto>>
{
    public async Task<Result<InvoiceChangedDto>> Handle(
        CancelInvoiceDraftCommand request,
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
        if (
            invoice.CancelDraft(request.Reason, access.UserId, timeProvider.GetUtcNow())
            != LifecycleTransitionOutcome.Succeeded
        )
        {
            return Result<InvoiceChangedDto>.Failure(InvoiceErrors.NotDraft());
        }
        context.SetOriginalVersion(invoice, request.Version);
        audit.Resource(invoice.Id, invoice.ContractCode);
        await context.SaveChangesAsync(cancellationToken);
        return Result<InvoiceChangedDto>.Success(new(invoice.Id, invoice.Version));
    }
}
