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

    // The policy only: the partition is a user id or an address. The framework does not say
    // whether the global limit or the endpoint policy rejected the request.
    [LoggerMessage(
        EventId = 3001,
        Level = LogLevel.Warning,
        Message = "Rate limit rejected a request to an endpoint with policy {Policy}."
    )]
    internal static partial void RateLimitRejected(this ILogger logger, string policy);
}
