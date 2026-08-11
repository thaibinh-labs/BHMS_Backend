using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Observability;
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
        problemDetails.Extensions.TryAdd("code", definition.Code);
        problemDetails.Extensions["traceId"] =
            CorrelationContext.TraceId is { Length: > 0 } traceId
                ? traceId
                : context.HttpContext.TraceIdentifier;
    }

    internal static string CodeFor(ConflictKind kind) => kind switch
    {
        ConflictKind.Duplicate => ApiErrorCodes.DuplicateResource,
        ConflictKind.Lifecycle => ApiErrorCodes.LifecycleConflict,
        ConflictKind.Concurrency => ApiErrorCodes.ConcurrencyConflict,
        _ => ApiErrorCodes.Conflict,
    };

    private static (string Title, string Type, string Code) ForStatus(int statusCode) => statusCode switch
    {
        StatusCodes.Status400BadRequest => (
            "One or more validation errors occurred.",
            "https://tools.ietf.org/html/rfc9110#section-15.5.1",
            ApiErrorCodes.ValidationFailed),
        StatusCodes.Status401Unauthorized => (
            "Authentication is required.",
            "https://tools.ietf.org/html/rfc9110#section-15.5.2",
            ApiErrorCodes.AuthenticationRequired),
        StatusCodes.Status403Forbidden => (
            "Access to this resource is forbidden.",
            "https://tools.ietf.org/html/rfc9110#section-15.5.4",
            ApiErrorCodes.Forbidden),
        StatusCodes.Status404NotFound => (
            "The specified resource was not found.",
            "https://tools.ietf.org/html/rfc9110#section-15.5.5",
            ApiErrorCodes.ResourceNotFound),
        StatusCodes.Status409Conflict => (
            "The request conflicts with the current resource state.",
            "https://tools.ietf.org/html/rfc9110#section-15.5.10",
            ApiErrorCodes.Conflict),
        StatusCodes.Status500InternalServerError => (
            "An unexpected error occurred.",
            "https://tools.ietf.org/html/rfc9110#section-15.6.1",
            ApiErrorCodes.UnexpectedError),
        _ => (
            ReasonPhrases.GetReasonPhrase(statusCode),
            "about:blank",
            ApiErrorCodes.HttpError),
    };
}
