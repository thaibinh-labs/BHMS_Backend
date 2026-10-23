using BHMS_Backend.Application.Common.Observability;
using BHMS_Backend.Web.Infrastructure.Messages;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;

namespace BHMS_Backend.Web.Infrastructure;

internal static class ApiProblemDetailsDefaults
{
    internal static void Customize(ProblemDetailsContext context)
    {
        var problemDetails = context.ProblemDetails;
        var statusCode = problemDetails.Status ?? context.HttpContext.Response.StatusCode;
        var definition = ForStatus(statusCode);

        problemDetails.Status = statusCode;
        problemDetails.Title ??= definition.Title;
        problemDetails.Type ??= definition.Type;
        problemDetails.Extensions.TryAdd(ProblemDetailsKeys.Code, definition.Code);
        problemDetails.Extensions[ProblemDetailsKeys.TraceId] = CorrelationContext.TraceId
            is { Length: > 0 } traceId
            ? traceId
            : context.HttpContext.TraceIdentifier;
    }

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
                ApiErrorCodes.Conflict
            ),
            StatusCodes.Status500InternalServerError => (
                HttpErrorMessages.UnexpectedTitle,
                "https://tools.ietf.org/html/rfc9110#section-15.6.1",
                ApiErrorCodes.UnexpectedError
            ),
            _ => (
                ReasonPhrases.GetReasonPhrase(statusCode),
                "about:blank",
                ApiErrorCodes.HttpError
            ),
        };
}
