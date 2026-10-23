namespace BHMS_Backend.Domain.Common;

/// <summary>Pure text checks. Callers own requiredness, normalization, and error presentation.</summary>
public static class TextRules
{
    public static bool FitsAfterTrimming(string? value, int maxLength) =>
        value is null || value.Trim().Length <= maxLength;

    public static bool HasNoControlCharacters(string? value) =>
        value is null || !value.Any(char.IsControl);

    public static bool IsRequired(string? value, int maxLength) =>
        !string.IsNullOrWhiteSpace(value)
        && FitsAfterTrimming(value, maxLength)
        && HasNoControlCharacters(value);
}
