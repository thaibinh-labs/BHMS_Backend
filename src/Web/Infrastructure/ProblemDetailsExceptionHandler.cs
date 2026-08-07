using BHMS_Backend.Application.Common.Exceptions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Infrastructure;

/// <summary>
/// Converts application exceptions into the stable API Problem Details contract.
/// Unknown exceptions become a generic 500 response and never expose internal details.
/// </summary>
public sealed class ProblemDetailsExceptionHandler(IProblemDetailsService problemDetailsService) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var problemDetails = exception switch
        {
            ValidationException validationException => (ProblemDetails)new ValidationProblemDetails(validationException.Errors)
            {
                Status = StatusCodes.Status400BadRequest,
            },
            NotFoundException notFoundException => new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Detail = notFoundException.Message,
            },
            UnauthorizedAccessException => new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
            },
            ForbiddenAccessException => new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
            },
            ConflictException conflictException => CreateConflictProblemDetails(conflictException),
            _ => new ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
            },
        };

        httpContext.Response.StatusCode = problemDetails.Status!.Value;
        await problemDetailsService.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problemDetails,
        });

        return true;
    }

    private static ProblemDetails CreateConflictProblemDetails(ConflictException exception)
    {
        var problemDetails = new ProblemDetails
        {
            Status = StatusCodes.Status409Conflict,
            Detail = exception.Message,
        };

        problemDetails.Extensions["code"] = ApiProblemDetailsDefaults.CodeFor(exception.Kind);

        if (exception.CurrentVersion is not null)
        {
            problemDetails.Extensions["currentVersion"] = exception.CurrentVersion;
        }

        return problemDetails;
    }
}
