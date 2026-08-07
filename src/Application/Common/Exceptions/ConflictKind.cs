namespace BHMS_Backend.Application.Common.Exceptions;

/// <summary>
/// Stable conflict groups shared by application use cases without coupling them to HTTP.
/// </summary>
public enum ConflictKind
{
    Duplicate,
    Lifecycle,
    Concurrency,
}
