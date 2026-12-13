using System.Text;
using System.Text.RegularExpressions;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Reports.Search;

/// <summary>
/// One search term read the ways the searchable fields compare it. The term is personal data when
/// it is a phone or a document number: it is never echoed, logged or put in a URL.
/// </summary>
internal sealed record SearchTerm(string Code, string Name, string? Phone, string DocumentNumber)
{
    private static readonly Regex s_phoneShape = new(@"^[0-9+\-.() ]+$", RegexOptions.Compiled);

    internal static bool IsValidLength(string? value) =>
        TextRules.Optional(value) is { } trimmed
        && trimmed.Length is >= SearchLimits.MinTermLength and <= SearchLimits.MaxTermLength
        && TextRules.HasNoControlCharacters(trimmed);

    /// <summary>Call only with a term that passed <see cref="IsValidLength"/>.</summary>
    internal static SearchTerm Parse(string value)
    {
        var trimmed = value.Trim();
        var phone = s_phoneShape.IsMatch(trimmed) ? TenantText.NormalizePhone(trimmed) : null;
        return new(
            CollapseWhitespace(trimmed).ToUpperInvariant(),
            TenantText.NormalizeName(trimmed),
            phone is not null && phone.Count(char.IsAsciiDigit) >= TenantText.PhoneMinimumDigits
                ? phone
                : null,
            TenantText.NormalizeDocumentNumber(trimmed)
        );
    }

    /// <summary>
    /// A LIKE pattern for "contains <paramref name="value"/>", with the pattern characters of the
    /// value escaped. A trigram index serves LIKE; the translation of Contains does not use it.
    /// </summary>
    internal static string Contains(string value) =>
        "%" + value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";

    // Stored codes are never altered; only the term is brought to their comparison form.
    private static string CollapseWhitespace(string value)
    {
        var builder = new StringBuilder(value.Length);
        var pendingSpace = false;
        foreach (var character in value)
        {
            if (char.IsWhiteSpace(character))
            {
                pendingSpace = true;
                continue;
            }
            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }
            builder.Append(character);
        }
        return builder.ToString();
    }
}
