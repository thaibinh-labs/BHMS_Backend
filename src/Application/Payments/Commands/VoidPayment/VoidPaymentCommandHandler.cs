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
            var method = PaymentValues.ParseMethod(replacement.Method);
            if (replacement.PaymentDate > today)
            {
                return Result<PaymentChangedDto>.Failure(PaymentErrors.DateInFuture());
            }
            if (!Payment.IsValidReference(method, replacement.Reference))
            {
                return Result<PaymentChangedDto>.Failure(PaymentErrors.ReferenceRequired());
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
            var propertyCode = await context
                .Properties.Where(property => property.Id == request.PropertyId)
                .Select(property => property.Code.Value)
                .SingleAsync(cancellationToken);
            var sequence = await sequences.NextAsync(
                PaymentSequences.Payment,
                request.PropertyId,
                cancellationToken
            );
            result = Payment.Record(
                request.PropertyId,
                payment.ContractId,
                propertyCode,
                sequence,
                details.Amount,
                details.PaymentDate,
                today,
                PaymentValues.ParseMethod(details.Method),
                details.Reference,
                details.Note,
                access.UserId,
                now,
                payment.Id
            );
            var allocated = await PaymentAllocator.ApplyAsync(
                context,
                result,
                details.Allocations,
                now,
                cancellationToken
            );
            if (allocated.IsFailure)
            {
                return Result<PaymentChangedDto>.Failure(allocated.Error);
            }
            context.Payments.Add(result);
        }
        audit.Resource(payment.Id, payment.Code);
        audit.Change([PaymentAuditDefinitions.Amount.Change(null, payment.Amount.ToString())]);
        await context.SaveChangesAsync(cancellationToken);
        return Result<PaymentChangedDto>.Success(new(result.Id, result.Version));
    }
}
