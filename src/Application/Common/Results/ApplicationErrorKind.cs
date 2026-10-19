namespace BHMS_Backend.Application.Common.Results;

public enum ApplicationErrorKind
{
    Validation,
    Unauthenticated,
    Forbidden,
    NotFound,
    Duplicate,
    Lifecycle,
    Concurrency,
}
