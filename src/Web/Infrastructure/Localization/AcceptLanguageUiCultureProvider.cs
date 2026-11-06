using Microsoft.AspNetCore.Localization;
using Microsoft.Net.Http.Headers;

namespace BHMS_Backend.Web.Infrastructure.Localization;

/// <summary>Bounds header processing while retaining framework parsing and culture matching.</summary>
internal sealed class AcceptLanguageUiCultureProvider : AcceptLanguageHeaderRequestCultureProvider
{
    internal const int MaximumHeaderLength = 4096;
    internal const int MaximumLanguageRanges = 16;

    public override Task<ProviderCultureResult?> DetermineProviderCultureResult(
        HttpContext httpContext
    )
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        var headers = httpContext.Request.Headers.AcceptLanguage;
        var length = 0;
        var ranges = 0;
        foreach (var header in headers)
        {
            if (header is null)
            {
                continue;
            }

            length += header.Length;
            if (length > MaximumHeaderLength)
            {
                return NullProviderCultureResult;
            }

            ranges += 1 + header.Count(character => character == ',');
            if (ranges > MaximumLanguageRanges)
            {
                return NullProviderCultureResult;
            }
        }

        if (
            !StringWithQualityHeaderValue.TryParseStrictList(
                headers.Select(value => value ?? string.Empty).ToArray(),
                out var parsed
            )
            || parsed.Count > MaximumLanguageRanges
            || parsed.Any(value => !IsLanguageRange(value.Value.ToString()))
            || headers.Any(value => value is not null && !HasValidQualitySyntax(value))
        )
        {
            return NullProviderCultureResult;
        }

        var candidates = parsed
            .Where(value => (value.Quality ?? 1) > 0 && value.Value != "*")
            .OrderByDescending(value => value.Quality ?? 1)
            .Select(value => value.Value)
            .ToList();

        return candidates.Count == 0
            ? NullProviderCultureResult
            : Task.FromResult<ProviderCultureResult?>(new ProviderCultureResult(candidates));
    }

    private static bool IsLanguageRange(string value)
    {
        if (value == "*")
        {
            return true;
        }

        // Accept-Language uses basic language ranges, not arbitrary HTTP tokens.
        var subtags = value.Split('-');
        return subtags[0].Length is >= 1 and <= 8
            && subtags[0].All(char.IsAsciiLetter)
            && subtags
                .Skip(1)
                .All(subtag =>
                    subtag.Length is >= 1 and <= 8 && subtag.All(char.IsAsciiLetterOrDigit)
                );
    }

    private static bool HasValidQualitySyntax(string header)
    {
        // The framework parser permits more than HTTP's three fractional quality digits.
        // TryParseStrictList remains responsible for token and numeric validity.
        foreach (var range in header.Split(','))
        {
            var separator = range.IndexOf(';');
            if (separator < 0)
            {
                continue;
            }

            var quality = range[(range.IndexOf('=', separator) + 1)..].Trim();
            if (
                quality.Length == 0
                || quality.Length > 5
                || quality[0] is not ('0' or '1')
                || (quality.Length > 1 && quality[1] != '.')
            )
            {
                return false;
            }
        }

        return true;
    }
}
