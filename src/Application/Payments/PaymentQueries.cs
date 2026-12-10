using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Payments;

namespace BHMS_Backend.Application.Payments;

internal static class PaymentQueries
{
    internal static async Task<Result<Payment>> FindInPropertyAsync(
        this IQueryable<Payment> payments,
        Guid propertyId,
        Guid paymentId,
        CancellationToken cancellationToken
    )
    {
        var payment = await payments
            .Include(candidate => candidate.Allocations)
            .Include(candidate => candidate.Refunds)
            .SingleOrDefaultAsync(
                candidate => candidate.Id == paymentId && candidate.PropertyId == propertyId,
                cancellationToken
            );
        return payment is null
            ? Result<Payment>.Failure(PaymentErrors.NotFound(paymentId))
            : Result<Payment>.Success(payment);
    }
}
