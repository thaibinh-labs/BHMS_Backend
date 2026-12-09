using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Payments;

namespace BHMS_Backend.Application.Payments;

/// <summary>What a payment or a refund must satisfy, shared by the commands that take one.</summary>
internal static class PaymentRules
{
    /// <summary>The error when the date is in the future or a bank transfer has no reference.</summary>
    internal static ApplicationError? CheckDateAndReference(
        DateOnly date,
        DateOnly today,
        PaymentMethod method,
        string? reference
    ) =>
        date > today ? PaymentErrors.DateInFuture()
        : !Payment.IsValidReference(method, reference) ? PaymentErrors.ReferenceRequired()
        : null;
}
