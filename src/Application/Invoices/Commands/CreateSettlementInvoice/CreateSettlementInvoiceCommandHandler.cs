using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Common;

namespace BHMS_Backend.Application.Invoices.Commands.CreateSettlementInvoice;

public sealed class CreateSettlementInvoiceCommandHandler(
    IApplicationDbContext context,
    IAuditScope audit,
    ICurrentAccess access,
    TimeProvider timeProvider
) : IRequestHandler<CreateSettlementInvoiceCommand, Result<InvoiceSettlementDto>>
{
    public async Task<Result<InvoiceSettlementDto>> Handle(
        CreateSettlementInvoiceCommand request,
        CancellationToken cancellationToken
    )
    {
        var now = timeProvider.GetUtcNow();
        var outcome = (
            await InvoiceDraftBuilder.BuildAsync(
                context,
                request.PropertyId,
                default,
                [request.ContractId],
                BusinessCalendar.Today(now),
                now,
                cancellationToken,
                settlement: true,
                actorId: access.UserId
            )
        ).Single();
        if (outcome.Failure is { } failure)
        {
            return Result<InvoiceSettlementDto>.Failure(
                failure.Code == InvoiceDraftBuilder.FailNotFound
                    ? ApplicationErrors.NotFound(
                        ResourceNames.Contract,
                        request.ContractId,
                        AuditReasonCode.TargetNotFound
                    )
                    : ApplicationErrors.Lifecycle(
                        failure.Message,
                        AuditReasonCode.InvoiceLifecycleConflict
                    )
            );
        }
        var stats = outcome.Stats!;
        audit.Resource(request.ContractId, outcome.ContractCode);
        await context.SaveChangesAsync(cancellationToken);
        return Result<InvoiceSettlementDto>.Success(
            new(
                outcome.Invoice?.Id,
                outcome.Invoice?.Version,
                stats.CancelledDrafts,
                stats.ReducedAmount,
                stats.ReversedAllocations
            )
        );
    }
}
