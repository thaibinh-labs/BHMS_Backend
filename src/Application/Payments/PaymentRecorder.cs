using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Payments;

namespace BHMS_Backend.Application.Payments;

/// <summary>What a recorded payment is made of, whether new or replacing a voided one.</summary>
public interface IPaymentDetails
{
    long Amount { get; }
    DateOnly PaymentDate { get; }
    string Method { get; }
    string? Reference { get; }
    string? Note { get; }
    IReadOnlyList<AllocationInput> Allocations { get; }
}

/// <summary>Numbers, records and allocates a payment; the caller has checked the details.</summary>
internal static class PaymentRecorder
{
    internal static async Task<Result<Payment>> RecordAsync(
        IApplicationDbContext context,
        IPropertySequences sequences,
        Guid propertyId,
        Guid? contractId,
        IPaymentDetails details,
        Guid? replacesPaymentId,
        Guid? actorId,
        DateTimeOffset now,
        DateOnly today,
        CancellationToken cancellationToken
    )
    {
        var propertyCode = await context
            .Properties.Where(property => property.Id == propertyId)
            .Select(property => property.Code.Value)
            .SingleAsync(cancellationToken);
        var sequence = await sequences.NextAsync(
            PaymentSequences.Payment,
            propertyId,
            cancellationToken
        );
        var payment = Payment.Record(
            propertyId,
            contractId,
            propertyCode,
            sequence,
            details.Amount,
            details.PaymentDate,
            today,
            PaymentValues.ParseMethod(details.Method),
            details.Reference,
            details.Note,
            actorId,
            now,
            replacesPaymentId
        );
        var allocated = await PaymentAllocator.ApplyAsync(
            context,
            payment,
            details.Allocations,
            now,
            cancellationToken
        );
        if (allocated.IsFailure)
        {
            return Result<Payment>.Failure(allocated.Error);
        }
        context.Payments.Add(payment);
        return Result<Payment>.Success(payment);
    }
}
