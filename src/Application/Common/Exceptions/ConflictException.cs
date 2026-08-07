namespace BHMS_Backend.Application.Common.Exceptions;

/// <summary>
/// Represents a stable semantic conflict that prevents a use case from completing.
/// The Web layer decides how the conflict is represented over HTTP.
/// </summary>
public sealed class ConflictException : Exception
{
    public ConflictException(
        ConflictKind kind,
        string message,
        string? currentVersion = null)
        : base(message)
    {
        Kind = kind;
        CurrentVersion = currentVersion;
    }

    public ConflictKind Kind { get; }

    public string? CurrentVersion { get; }
}
