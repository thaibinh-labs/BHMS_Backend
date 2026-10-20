using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Properties;

internal static class PropertyErrors
{
    internal static ApplicationError Concurrency(string message, uint? currentVersion = null) =>
        ApplicationErrors.Concurrency(
            message,
            currentVersion: currentVersion?.ToString(
                System.Globalization.CultureInfo.InvariantCulture
            )
        );
}
