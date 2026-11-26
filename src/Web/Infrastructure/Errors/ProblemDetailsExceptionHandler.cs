using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Infrastructure.Errors;

public sealed class ProblemDetailsExceptionHandler(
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
            logger.UnexpectedException(
                exception.GetType().FullName!,
                ApiProblemDetailsDefaults.TraceIdOf(httpContext)
            );
        }

        httpContext.Response.StatusCode = status;
        await ApiProblemDetailsDefaults.WriteAsync(
            httpContext,
            new ProblemDetails { Status = status },
            problemDetailsService
        );
        return true;
    }
}
