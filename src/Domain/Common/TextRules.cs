namespace BHMS_Backend.Domain.Common;

/// <summary>
/// Pure text checks and the one trimming rule. Lengths count Unicode code points after
/// trimming, so an emoji counts once. Callers own error presentation.
/// </summary>
public static class TextRules
{
    /// <summary>Trims an optional value; empty or whitespace-only becomes null.</summary>
    public static string? Optional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public static bool FitsAfterTrimming(string? value, int maxLength) =>
        value is null || value.Trim().EnumerateRunes().Count() <= maxLength;

    public static bool HasNoControlCharacters(string? value) =>
        HasNoControlCharacters(value, false);

    public static bool HasNoControlCharacters(string? value, bool allowNewlines)
    {
        if (value is null)
        {
            return true;
        }
        var text = allowNewlines ? value.Replace("\r\n", "\n", StringComparison.Ordinal) : value;
        return !text.Any(character =>
            char.IsControl(character) && !(allowNewlines && character == '\n')
        );
    }

    public static bool IsRequired(string? value, int maxLength, bool allowNewlines = false) =>
        !string.IsNullOrWhiteSpace(value) && IsOptional(value, maxLength, allowNewlines);

    /// <summary>Null and whitespace-only pass, because they become null.</summary>
    public static bool IsOptional(string? value, int maxLength, bool allowNewlines = false) =>
        string.IsNullOrWhiteSpace(value)
        || (FitsAfterTrimming(value, maxLength) && HasNoControlCharacters(value, allowNewlines));
}
