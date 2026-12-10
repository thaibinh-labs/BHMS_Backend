using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Payments.Auditing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Payments.Commands.ReversePaymentAllocation;

public sealed class ReversePaymentAllocationCommandHandler(
    IApplicationDbContext context,
    IAuditScope audit,
    TimeProvider timeProvider
) : IRequestHandler<ReversePaymentAllocationCommand, Result<PaymentChangedDto>>
{
    public async Task<Result<PaymentChangedDto>> Handle(
        ReversePaymentAllocationCommand request,
        CancellationToken cancellationToken
    )
    {
        var loaded = await context.Payments.FindInPropertyAsync(
            request.PropertyId,
            request.PaymentId,
            cancellationToken
        );
        if (loaded.IsFailure)
        {
            return Result<PaymentChangedDto>.Failure(loaded.Error);
        }
        var payment = loaded.Value;
        if (payment.Version != request.Version)
        {
            return Result<PaymentChangedDto>.Failure(PaymentErrors.Concurrency());
        }
        var now = timeProvider.GetUtcNow();
        if (
            payment.ReverseAllocation(request.AllocationId, request.Reason, now, out var reversal)
            != LifecycleTransitionOutcome.Succeeded
        )
        {
            return Result<PaymentChangedDto>.Failure(PaymentErrors.AllocationNotActive());
        }
        context.PaymentAllocations.Add(reversal!);
        await PaymentAllocator.TouchInvoicesAsync(context, [reversal!], now, cancellationToken);
        context.SetOriginalVersion(payment, request.Version);
        audit.Resource(payment.Id, payment.Code);
        audit.Change([PaymentAuditDefinitions.Amount.Change(null, reversal!.Amount.ToString())]);
        await context.SaveChangesAsync(cancellationToken);
        return Result<PaymentChangedDto>.Success(new(payment.Id, payment.Version));
    }
}
