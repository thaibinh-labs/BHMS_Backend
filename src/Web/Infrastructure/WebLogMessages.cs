namespace BHMS_Backend.Web.Infrastructure;

internal static partial class WebLogMessages
{
    [LoggerMessage(
        EventId = 3000,
        Level = LogLevel.Error,
        Message = "Unexpected {ExceptionType} handled for trace {TraceId}."
    )]
    internal static partial void UnexpectedException(
        this ILogger logger,
        string exceptionType,
        string traceId
    );

    // The policy only: the partition is a user id or an address.
    [LoggerMessage(
        EventId = 3001,
        Level = LogLevel.Warning,
        Message = "Request rejected by the {Policy} rate limit."
    )]
    internal static partial void RateLimitRejected(this ILogger logger, string policy);
}
