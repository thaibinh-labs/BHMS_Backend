using System.Globalization;
using System.Text;

namespace BHMS_Backend.Domain.Tenants;

/// <summary>Tenant field checks and normalizers. Lengths count Unicode code points after trimming.</summary>
public static class TenantText
{
    public const int PhoneMinimumDigits = 3;

    /// <summary>Trims an optional value; empty or whitespace-only becomes null.</summary>
    public static string? Optional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public static bool IsRequired(string? value, int maxLength, bool allowNewlines = false) =>
        !string.IsNullOrWhiteSpace(value) && IsOptional(value, maxLength, allowNewlines);

    /// <summary>Null and whitespace-only pass, because they become null.</summary>
    public static bool IsOptional(string? value, int maxLength, bool allowNewlines = false)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }
        var trimmed = value.Trim();
        if (trimmed.EnumerateRunes().Count() > maxLength)
        {
            return false;
        }
        var text = allowNewlines
            ? trimmed.Replace("\r\n", "\n", StringComparison.Ordinal)
            : trimmed;
        return !text.Any(character =>
            char.IsControl(character) && !(allowNewlines && character == '\n')
        );
    }

    public static bool IsValidPhone(string? value, int maxLength)
    {
        if (!IsRequired(value, maxLength))
        {
            return false;
        }
        var phone = value!.Trim();
        var digits = 0;
        for (var index = 0; index < phone.Length; index++)
        {
            var character = phone[index];
            if (char.IsAsciiDigit(character))
            {
                digits++;
            }
            else if (
                !(character == '+' && index == 0)
                && character is not (' ' or '-' or '.' or '(' or ')')
            )
            {
                return false;
            }
        }
        return digits >= PhoneMinimumDigits;
    }

    public static bool IsValidEmail(string? value, int maxLength)
    {
        if (!IsRequired(value, maxLength))
        {
            return false;
        }
        var email = value!.Trim();
        var at = email.IndexOf('@', StringComparison.Ordinal);
        return at > 0
            && at == email.LastIndexOf('@')
            && at < email.Length - 1
            && !email.Any(char.IsWhiteSpace);
    }

    /// <summary>Trimmed and upper-cased (invariant); leading zeros and punctuation are kept.</summary>
    public static string NormalizeDocumentNumber(string value) => value.Trim().ToUpperInvariant();

    /// <summary>A leading plus is kept; every other non-digit is removed.</summary>
    public static string NormalizePhone(string value)
    {
        var trimmed = value.Trim();
        var digits = new string(trimmed.Where(char.IsAsciiDigit).ToArray());
        return trimmed.StartsWith('+') ? "+" + digits : digits;
    }

    /// <summary>Accents removed (đ/Đ become D), upper-cased, whitespace runs collapsed.</summary>
    public static string NormalizeName(string value)
    {
        var decomposed = value
            .Replace('đ', 'd')
            .Replace('Đ', 'D')
            .Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        var pendingSpace = false;
        foreach (var character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }
            if (char.IsWhiteSpace(character))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }
            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }
            builder.Append(char.ToUpperInvariant(character));
        }
        return builder.ToString().Normalize(NormalizationForm.FormC);
    }
}
