using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Payments;

public static class PaymentConstraintNames
{
    public const string CodeUnique = "UX_Payments_PropertyId_CodeSequence";

    internal static IReadOnlyDictionary<string, Func<ApplicationError>> Errors { get; } =
        new Dictionary<string, Func<ApplicationError>> { [CodeUnique] = PaymentErrors.Concurrency };
}
