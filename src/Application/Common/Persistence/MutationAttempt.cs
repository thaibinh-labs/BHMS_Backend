using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Common.Persistence;

public sealed class MutationAttempt
{
    private ApplicationError? _staleRevisionError;

    internal MutationAttempt(int number) => Number = number;

    public int Number { get; }

    public MutationAuditContext? AuditContext { get; set; }

    public Result<TState> RejectStaleRevision<TState>(string denialReason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(denialReason);
        _staleRevisionError = ConcurrencyError(denialReason);
        return Result<TState>.Failure(_staleRevisionError);
    }

    internal bool IsStaleRevision(ApplicationError error) =>
        ReferenceEquals(error, _staleRevisionError);

    internal static ApplicationError ConcurrencyError(string? denialReason = null) =>
        ApplicationErrors.Concurrency(denialReason: denialReason);
}
