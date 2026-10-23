using BHMS_Backend.Domain.Common;

namespace BHMS_Backend.Application.Common.Validation;

public static class BusinessReasonRules
{
    public const int MaxLength = 500;

    public static bool IsValid(string? value) => TextRules.IsRequired(value, MaxLength);
}
