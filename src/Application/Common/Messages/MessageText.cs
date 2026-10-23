using System.Globalization;

namespace BHMS_Backend.Application.Common.Messages;

internal static class MessageText
{
    internal static string Format(string template, params object?[] args) =>
        string.Format(CultureInfo.InvariantCulture, template, args);
}
