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
}
