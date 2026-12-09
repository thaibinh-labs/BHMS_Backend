using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Payments.Auditing;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Payments;

namespace BHMS_Backend.Application.Payments.Commands.RecordPayment;

public sealed class RecordPaymentCommandHandler(
    IApplicationDbContext context,
    IAuditScope audit,
    IPropertySequences sequences,
    ICurrentAccess access,
    TimeProvider timeProvider
) : IRequestHandler<RecordPaymentCommand, Result<PaymentChangedDto>>
{
    public async Task<Result<PaymentChangedDto>> Handle(
        RecordPaymentCommand request,
        CancellationToken cancellationToken
    )
    {
        var now = timeProvider.GetUtcNow();
        var today = BusinessCalendar.Today(now);
        var invalid = PaymentRules.CheckDateAndReference(
            request.PaymentDate,
            today,
            PaymentValues.ParseMethod(request.Method),
            request.Reference
        );
        if (invalid is not null)
        {
            return Result<PaymentChangedDto>.Failure(invalid);
        }
        if (
            request.ContractId is { } contractId
            && !await context.Contracts.AnyAsync(
                contract => contract.Id == contractId && contract.PropertyId == request.PropertyId,
                cancellationToken
            )
        )
        {
            return Result<PaymentChangedDto>.Failure(PaymentErrors.ContractNotFound());
        }
        var recorded = await PaymentRecorder.RecordAsync(
            context,
            sequences,
            request.PropertyId,
            request.ContractId,
            request,
            replacesPaymentId: null,
            access.UserId,
            now,
            today,
            cancellationToken
        );
        if (recorded.IsFailure)
        {
            return Result<PaymentChangedDto>.Failure(recorded.Error);
        }
        var payment = recorded.Value;
        audit.Resource(payment.Id, payment.Code);
        audit.Change([
            PaymentAuditDefinitions.Code.Change(null, payment.Code),
            PaymentAuditDefinitions.Amount.Change(null, payment.Amount.ToString()),
            PaymentAuditDefinitions.Method.Change(null, request.Method),
        ]);
        await context.SaveChangesAsync(cancellationToken);
        return Result<PaymentChangedDto>.Success(new(payment.Id, payment.Version));
    }
}
