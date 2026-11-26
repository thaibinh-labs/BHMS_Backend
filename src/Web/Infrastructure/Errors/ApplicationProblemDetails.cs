using BHMS_Backend.Application.Common.Results;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Infrastructure.Errors;

public static class ApplicationProblemDetails
{
    /// <summary>Maps a deliberately safe rejection without serializing its internal audit metadata.</summary>
    public static ProblemHttpResult ToHttpResult(this ApplicationError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        var status = error.Kind switch
        {
            ApplicationErrorKind.Validation => StatusCodes.Status400BadRequest,
            ApplicationErrorKind.Unauthenticated => StatusCodes.Status401Unauthorized,
            ApplicationErrorKind.Forbidden => StatusCodes.Status403Forbidden,
            ApplicationErrorKind.NotFound => StatusCodes.Status404NotFound,
            ApplicationErrorKind.Duplicate
            or ApplicationErrorKind.Lifecycle
            or ApplicationErrorKind.Concurrency => StatusCodes.Status409Conflict,
            _ => throw new ArgumentOutOfRangeException(nameof(error)),
        };

        ProblemDetails problem =
            error.Kind == ApplicationErrorKind.Validation
                ? new ValidationProblemDetails(
                    error.FieldErrors.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray())
                )
                : new ProblemDetails();

        if (
            error.Kind
            is ApplicationErrorKind.NotFound
                or ApplicationErrorKind.Duplicate
                or ApplicationErrorKind.Lifecycle
                or ApplicationErrorKind.Concurrency
        )
        {
            problem.Detail = error.SafeMessage;
        }

        var conflictCode = error.Kind switch
        {
            ApplicationErrorKind.Duplicate => ApiErrorCodes.DuplicateResource,
            ApplicationErrorKind.Lifecycle => ApiErrorCodes.LifecycleConflict,
            ApplicationErrorKind.Concurrency => ApiErrorCodes.ConcurrencyConflict,
            _ => null,
        };
        if (conflictCode is not null)
        {
            problem.Extensions[ProblemDetailsKeys.Code] = conflictCode;
        }

        if (error.CurrentVersion is not null)
        {
            problem.Extensions[ProblemDetailsKeys.CurrentVersion] = error.CurrentVersion;
        }

        problem.Status = status;
        ApiProblemDetailsDefaults.PrepareGenericTitle(problem);
        // Execution uses the same Problem Details service and customization as the exception path.
        return TypedResults.Problem(problem);
    }
}
