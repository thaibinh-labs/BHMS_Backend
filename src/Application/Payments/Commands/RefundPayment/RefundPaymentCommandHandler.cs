using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Payments.Auditing;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Payments;

namespace BHMS_Backend.Application.Payments.Commands.RefundPayment;

public sealed class RefundPaymentCommandHandler(
    IApplicationDbContext context,
    IAuditScope audit,
    ICurrentAccess access,
    TimeProvider timeProvider
) : IRequestHandler<RefundPaymentCommand, Result<PaymentChangedDto>>
{
    public async Task<Result<PaymentChangedDto>> Handle(
        RefundPaymentCommand request,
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
        var method = PaymentValues.ParseMethod(request.Method);
        if (payment.IsVoided)
        {
            return Result<PaymentChangedDto>.Failure(PaymentErrors.NotCorrectable());
        }
        if (request.RefundDate > today)
        {
            return Result<PaymentChangedDto>.Failure(PaymentErrors.DateInFuture());
        }
        if (!Payment.IsValidReference(method, request.Reference))
        {
            return Result<PaymentChangedDto>.Failure(PaymentErrors.ReferenceRequired());
        }
        if (request.Amount > payment.Unallocated)
        {
            return Result<PaymentChangedDto>.Failure(PaymentErrors.RefundExceeds());
        }
        var refund = payment.Refund(
            request.Amount,
            request.RefundDate,
            today,
            method,
            request.Reference,
            request.Reason,
            access.UserId,
            now
        );
        context.PaymentRefunds.Add(refund);
        context.SetOriginalVersion(payment, request.Version);
        audit.Resource(payment.Id, payment.Code);
        audit.Change([PaymentAuditDefinitions.Amount.Change(null, refund.Amount.ToString())]);
        await context.SaveChangesAsync(cancellationToken);
        return Result<PaymentChangedDto>.Success(new(payment.Id, payment.Version));
    }
}
