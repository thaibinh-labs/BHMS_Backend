using System.Globalization;

namespace BHMS_Backend.Application.Common.Messages;

internal static class MessageText
{
    internal static string Format(string template, params object?[] args) =>
        string.Format(CultureInfo.InvariantCulture, template, args);

    /// <summary>A date as <c>yyyy-MM-dd</c>, the same in every culture.</summary>
    internal static string Date(DateOnly value) =>
        value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
