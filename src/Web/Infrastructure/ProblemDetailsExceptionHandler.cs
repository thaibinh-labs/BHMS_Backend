using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Infrastructure;

/// <summary>Raised by Web code that needs the signed-in user and finds none.</summary>
public sealed class AuthenticationRequiredException()
    : InvalidOperationException("An authenticated user is required.");

public sealed partial class ProblemDetailsExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<ProblemDetailsExceptionHandler> logger
) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken
    )
    {
        // Binding failures contain submitted JSON/provider details; preserve only their safe status.
        // Business rejections are mapped from Results at endpoints.
        var status = exception switch
        {
            BadHttpRequestException { StatusCode: >= 400 and < 500 } binding => binding.StatusCode,
            AuthenticationRequiredException => StatusCodes.Status401Unauthorized,
            _ => StatusCodes.Status500InternalServerError,
        };

        // .NET 10 no longer logs exceptions an IExceptionHandler handles, so log here. Only the
        // type and trace id: messages and stacks can carry submitted values or provider details.
        if (status == StatusCodes.Status500InternalServerError)
        {
            var traceId = Activity.Current?.TraceId.ToString() ?? httpContext.TraceIdentifier;
            LogUnexpected(logger, exception.GetType().FullName!, traceId);
        }

        httpContext.Response.StatusCode = status;
        await ApiProblemDetailsDefaults.WriteAsync(
            httpContext,
            new ProblemDetails { Status = status },
            problemDetailsService
        );
        return true;
    }

    [LoggerMessage(
        EventId = 5000,
        Level = LogLevel.Error,
        Message = "Unexpected {ExceptionType} handled for trace {TraceId}."
    )]
    private static partial void LogUnexpected(ILogger logger, string exceptionType, string traceId);
}
