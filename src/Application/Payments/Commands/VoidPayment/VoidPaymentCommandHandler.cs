using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Payments.Auditing;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Payments;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Payments.Commands.VoidPayment;

public sealed class VoidPaymentCommandHandler(
    IApplicationDbContext context,
    IAuditScope audit,
    IPropertySequences sequences,
    ICurrentAccess access,
    TimeProvider timeProvider
) : IRequestHandler<VoidPaymentCommand, Result<PaymentChangedDto>>
{
    public async Task<Result<PaymentChangedDto>> Handle(
        VoidPaymentCommand request,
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
        var today = BusinessCalendar.Today(now);
        if (request.Replacement is { } replacement)
        {
            var invalid = PaymentRules.CheckDateAndReference(
                replacement.PaymentDate,
                today,
                PaymentValues.ParseMethod(replacement.Method),
                replacement.Reference
            );
            if (invalid is not null)
            {
                return Result<PaymentChangedDto>.Failure(invalid);
            }
        }
        if (
            payment.Void(request.Reason, access.UserId, now, out var reversals)
            != LifecycleTransitionOutcome.Succeeded
        )
        {
            return Result<PaymentChangedDto>.Failure(PaymentErrors.NotCorrectable());
        }
        context.PaymentAllocations.AddRange(reversals);
        await PaymentAllocator.TouchInvoicesAsync(context, reversals, now, cancellationToken);
        context.SetOriginalVersion(payment, request.Version);
        var result = payment;
        if (request.Replacement is { } details)
        {
            // The replacement's allocation check reads balances from the database.
            await context.SaveChangesAsync(cancellationToken);
            var recorded = await PaymentRecorder.RecordAsync(
                context,
                sequences,
                request.PropertyId,
                payment.ContractId,
                details,
                payment.Id,
                access.UserId,
                now,
                today,
                cancellationToken
            );
            if (recorded.IsFailure)
            {
                return Result<PaymentChangedDto>.Failure(recorded.Error);
            }
            result = recorded.Value;
        }
        audit.Resource(payment.Id, payment.Code);
        audit.Change([PaymentAuditDefinitions.Amount.Change(payment.Amount.ToString(), "0")]);
        await context.SaveChangesAsync(cancellationToken);
        return Result<PaymentChangedDto>.Success(new(result.Id, result.Version));
    }
}
