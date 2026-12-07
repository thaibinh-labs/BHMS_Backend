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
        var method = PaymentValues.ParseMethod(request.Method);
        if (request.PaymentDate > today)
        {
            return Result<PaymentChangedDto>.Failure(PaymentErrors.DateInFuture());
        }
        if (!Payment.IsValidReference(method, request.Reference))
        {
            return Result<PaymentChangedDto>.Failure(PaymentErrors.ReferenceRequired());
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
        var propertyCode = await context
            .Properties.Where(property => property.Id == request.PropertyId)
            .Select(property => property.Code.Value)
            .SingleAsync(cancellationToken);
        var sequence = await sequences.NextAsync(
            PaymentSequences.Payment,
            request.PropertyId,
            cancellationToken
        );
        var payment = Payment.Record(
            request.PropertyId,
            request.ContractId,
            propertyCode,
            sequence,
            request.Amount,
            request.PaymentDate,
            today,
            method,
            request.Reference,
            request.Note,
            access.UserId,
            now
        );
        var allocated = await PaymentAllocator.ApplyAsync(
            context,
            payment,
            request.Allocations,
            now,
            cancellationToken
        );
        if (allocated.IsFailure)
        {
            return Result<PaymentChangedDto>.Failure(allocated.Error);
        }
        context.Payments.Add(payment);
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
