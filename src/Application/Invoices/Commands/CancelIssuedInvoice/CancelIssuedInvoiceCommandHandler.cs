using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Invoices;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Invoices.Commands.CancelIssuedInvoice;

public sealed class CancelIssuedInvoiceCommandHandler(
    IApplicationDbContext context,
    IAuditScope audit,
    ICurrentAccess access,
    TimeProvider timeProvider
) : IRequestHandler<CancelIssuedInvoiceCommand, Result<InvoiceChangedDto>>
{
    public async Task<Result<InvoiceChangedDto>> Handle(
        CancelIssuedInvoiceCommand request,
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
        if (invoice.Status != InvoiceStatus.Issued)
        {
            return Result<InvoiceChangedDto>.Failure(InvoiceErrors.NotIssued());
        }
        var allocated = (
            await InvoiceBalances.AllocatedAsync(context, [invoice.Id], cancellationToken)
        ).GetValueOrDefault(invoice.Id);
        if (
            allocated != 0
            || invoice.CancelIssued(request.Reason, access.UserId, timeProvider.GetUtcNow())
                != LifecycleTransitionOutcome.Succeeded
        )
        {
            return Result<InvoiceChangedDto>.Failure(InvoiceErrors.CancelBlocked());
        }
        context.SetOriginalVersion(invoice, request.Version);
        audit.Resource(invoice.Id, invoice.Code);
        await context.SaveChangesAsync(cancellationToken);
        return Result<InvoiceChangedDto>.Success(new(invoice.Id, invoice.Version));
    }
}
