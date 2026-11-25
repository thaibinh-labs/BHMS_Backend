namespace BHMS_Backend.Domain.Common;

/// <summary>The throwing form of <see cref="TextRules"/>: returns the trimmed value or rejects it.</summary>
public static class TextGuard
{
    public static string Required(string? value, int maxLength, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("A value is required.", parameterName);
        }

        return Checked(value.Trim(), maxLength, parameterName);
    }

    /// <summary>A blank value becomes null.</summary>
    public static string? Optional(string? value, int maxLength, string parameterName) =>
        string.IsNullOrWhiteSpace(value) ? null : Checked(value.Trim(), maxLength, parameterName);

    private static string Checked(string value, int maxLength, string parameterName)
    {
        if (!TextRules.FitsAfterTrimming(value, maxLength))
        {
            throw new ArgumentException(
                $"A value cannot exceed {maxLength} characters.",
                parameterName
            );
        }

        if (!TextRules.HasNoControlCharacters(value))
        {
            throw new ArgumentException(
                "A value cannot contain control characters.",
                parameterName
            );
        }

        return value;
    }
}
