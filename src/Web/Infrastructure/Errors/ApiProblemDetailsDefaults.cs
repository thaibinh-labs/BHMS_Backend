using System.Globalization;
using BHMS_Backend.Application.Common.Observability;
using BHMS_Backend.Web.Infrastructure.Messages;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Infrastructure.Errors;

internal static class ApiProblemDetailsDefaults
{
    internal static void PrepareGenericTitle(ProblemDetails problemDetails)
    {
        problemDetails.Title = ForStatus(problemDetails.Status!.Value).Title;
    }

    internal static async Task WriteAsync(
        HttpContext context,
        ProblemDetails problemDetails,
        IProblemDetailsService problemDetailsService
    )
    {
        if (context.Response.HasStarted)
        {
            return;
        }

        PrepareGenericTitle(problemDetails);
        context.Response.StatusCode = problemDetails.Status!.Value;
        if (HttpMethods.IsHead(context.Request.Method))
        {
            return;
        }

        if (
            !await problemDetailsService.TryWriteAsync(
                new ProblemDetailsContext { HttpContext = context, ProblemDetails = problemDetails }
            )
        )
        {
            context.Response.ContentType = "text/plain; charset=utf-8";
            await context.Response.WriteAsync(problemDetails.Title!, context.RequestAborted);
        }
    }

    internal static void Customize(ProblemDetailsContext context)
    {
        var problemDetails = context.ProblemDetails;
        var statusCode = problemDetails.Status ?? context.HttpContext.Response.StatusCode;
        var definition = ForStatus(statusCode);

        problemDetails.Status = statusCode;
        problemDetails.Title ??= definition.Title;
        problemDetails.Type ??= definition.Type;
        problemDetails.Extensions.TryAdd(ProblemDetailsKeys.Code, definition.Code);
        problemDetails.Extensions[ProblemDetailsKeys.TraceId] = TraceIdOf(context.HttpContext);
    }

    internal static string TraceIdOf(HttpContext httpContext) =>
        CorrelationContext.TraceId is { Length: > 0 } traceId
            ? traceId
            : httpContext.TraceIdentifier;

    private static (string Title, string Type, string Code) ForStatus(int statusCode) =>
        statusCode switch
        {
            StatusCodes.Status400BadRequest => (
                HttpErrorMessages.ValidationTitle,
                "https://tools.ietf.org/html/rfc9110#section-15.5.1",
                ApiErrorCodes.ValidationFailed
            ),
            StatusCodes.Status401Unauthorized => (
                HttpErrorMessages.AuthenticationRequiredTitle,
                "https://tools.ietf.org/html/rfc9110#section-15.5.2",
                ApiErrorCodes.AuthenticationRequired
            ),
            StatusCodes.Status403Forbidden => (
                HttpErrorMessages.ForbiddenTitle,
                "https://tools.ietf.org/html/rfc9110#section-15.5.4",
                ApiErrorCodes.Forbidden
            ),
            StatusCodes.Status404NotFound => (
                HttpErrorMessages.NotFoundTitle,
                "https://tools.ietf.org/html/rfc9110#section-15.5.5",
                ApiErrorCodes.ResourceNotFound
            ),
            StatusCodes.Status409Conflict => (
                HttpErrorMessages.ConflictTitle,
                "https://tools.ietf.org/html/rfc9110#section-15.5.10",
                // Every Application 409 sets a specific code; anything else is a generic HTTP error.
                ApiErrorCodes.HttpError
            ),
            StatusCodes.Status500InternalServerError => (
                HttpErrorMessages.UnexpectedTitle,
                "https://tools.ietf.org/html/rfc9110#section-15.6.1",
                ApiErrorCodes.UnexpectedError
            ),
            StatusCodes.Status405MethodNotAllowed => (
                HttpErrorMessages.MethodNotAllowedTitle,
                "about:blank",
                ApiErrorCodes.HttpError
            ),
            StatusCodes.Status415UnsupportedMediaType => (
                HttpErrorMessages.UnsupportedMediaTypeTitle,
                "about:blank",
                ApiErrorCodes.HttpError
            ),
            StatusCodes.Status429TooManyRequests => (
                HttpErrorMessages.TooManyRequestsTitle,
                "about:blank",
                ApiErrorCodes.HttpError
            ),
            _ => (
                string.Format(
                    CultureInfo.InvariantCulture,
                    HttpErrorMessages.HttpErrorTitle,
                    statusCode
                ),
                "about:blank",
                ApiErrorCodes.HttpError
            ),
        };
}
