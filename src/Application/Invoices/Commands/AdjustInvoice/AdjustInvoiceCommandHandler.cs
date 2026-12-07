using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Invoices.Auditing;
using BHMS_Backend.Domain.Invoices;

namespace BHMS_Backend.Application.Invoices.Commands.AdjustInvoice;

public sealed class AdjustInvoiceCommandHandler(
    IApplicationDbContext context,
    IAuditScope audit,
    ICurrentAccess access,
    TimeProvider timeProvider
) : IRequestHandler<AdjustInvoiceCommand, Result<InvoiceChangedDto>>
{
    public async Task<Result<InvoiceChangedDto>> Handle(
        AdjustInvoiceCommand request,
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
        var before = invoice.AdjustedTotal;
        if (before + request.Amount < Math.Max(0, allocated))
        {
            return Result<InvoiceChangedDto>.Failure(InvoiceErrors.AdjustmentTooLow());
        }
        invoice.Adjust(
            request.Amount,
            request.Description,
            request.Reason,
            allocated,
            access.UserId,
            timeProvider.GetUtcNow(),
            out var adjustment
        );
        context.InvoiceAdjustments.Add(adjustment!);
        context.SetOriginalVersion(invoice, request.Version);
        audit.Resource(invoice.Id, invoice.Code);
        audit.Change([
            InvoiceAuditDefinitions.Total.Change(
                before.ToString(),
                invoice.AdjustedTotal.ToString()
            ),
        ]);
        await context.SaveChangesAsync(cancellationToken);
        return Result<InvoiceChangedDto>.Success(new(invoice.Id, invoice.Version));
    }
}
