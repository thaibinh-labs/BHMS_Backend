using System.Globalization;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Common.Auditing;

public static class AuditValueFormats
{
    public const string Set = "set";
    public const string Unset = "unset";

    public static string? Boolean(bool? value) => value?.ToString();

    public static bool IsBoolean(string? value) =>
        value is null || value == bool.TrueString || value == bool.FalseString;

    public static string? Identifier(Guid? value) => value?.ToString("D");

    public static bool IsIdentifier(string? value) =>
        value is null || Guid.TryParseExact(value, "D", out var id) && id != Guid.Empty;

    public static string? Integer(int? value) => value?.ToString(CultureInfo.InvariantCulture);

    public static bool IsInteger(string? value) =>
        value is null
        || int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _);

    public static string Presence(string? value) => value is null ? Unset : Set;

    public static string? Capabilities(IEnumerable<string>? values) =>
        values is null ? null : string.Join(',', values.Order(StringComparer.Ordinal));

    public static bool IsCapabilities(string? value) =>
        value is null or "" || value.Split(',').All(CapabilityCatalog.IsKnown);

    public static string? Identifiers(IEnumerable<Guid>? values) =>
        values is null
            ? null
            : string.Join(',', values.Order().Select(value => value.ToString("D")));

    public static bool IsIdentifiers(string? value) =>
        value is null or "" || value.Split(',').All(IsIdentifier);

    public static string? Assignments(IEnumerable<PropertyAccessAssignment>? values) =>
        values is null
            ? null
            : string.Join(
                ';',
                values
                    .OrderBy(value => value.PropertyId)
                    .Select(value =>
                        $"{value.PropertyId:D}:{value.RoleId:D}:{Capabilities(value.ExtraCapabilities)}"
                    )
            );

    public static bool IsAssignments(string? value) =>
        value is null or ""
        || value
            .Split(';')
            .All(item =>
            {
                var parts = item.Split(':');

                return parts.Length == 3
                    && IsIdentifier(parts[0])
                    && parts[0].Length > 0
                    && IsIdentifier(parts[1])
                    && parts[1].Length > 0
                    && IsCapabilities(parts[2]);
            });
}
