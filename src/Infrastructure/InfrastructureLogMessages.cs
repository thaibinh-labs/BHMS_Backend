using Microsoft.Extensions.Logging;

namespace BHMS_Backend.Infrastructure;

internal static partial class InfrastructureLogMessages
{
    [LoggerMessage(
        EventId = 2000,
        Level = LogLevel.Error,
        Message = "Database migration failed. ExceptionType={ExceptionType}"
    )]
    internal static partial void MigrationFailed(this ILogger logger, string exceptionType);

    [LoggerMessage(
        EventId = 2001,
        Level = LogLevel.Error,
        Message = "Database seeding failed. ExceptionType={ExceptionType}"
    )]
    internal static partial void SeedingFailed(this ILogger logger, string exceptionType);

    [LoggerMessage(
        EventId = 2002,
        Level = LogLevel.Information,
        Message = "An active Owner already exists; one-time setup was skipped."
    )]
    internal static partial void BootstrapOwnerSkipped(this ILogger logger);

    [LoggerMessage(
        EventId = 2003,
        Level = LogLevel.Information,
        Message = "Bootstrap Owner was created. Remove the one-time bootstrap secret configuration."
    )]
    internal static partial void BootstrapOwnerCreated(this ILogger logger);

    [LoggerMessage(
        EventId = 2004,
        Level = LogLevel.Warning,
        Message = "A Tenant file could not be deleted and is now unreferenced. ExceptionType={ExceptionType}"
    )]
    internal static partial void TenantFileDeleteFailed(this ILogger logger, string exceptionType);
}
