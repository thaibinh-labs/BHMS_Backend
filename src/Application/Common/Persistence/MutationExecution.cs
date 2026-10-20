using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Common.Persistence;

public sealed class MutationExecution<TState, TOutcome>
    where TOutcome : IApplicationResult<TOutcome>
{
    public MutationExecution(
        MutationProfile profile,
        Func<MutationAttempt, CancellationToken, Task<Result<TState>>> executeAsync,
        Func<TState, TOutcome> complete
    )
    {
        ArgumentNullException.ThrowIfNull(executeAsync);
        ArgumentNullException.ThrowIfNull(complete);
        if (!Enum.IsDefined(profile))
        {
            throw new ArgumentOutOfRangeException(nameof(profile));
        }

        Profile = profile;
        ExecuteAsync = executeAsync;
        Complete = complete;
    }

    public MutationProfile Profile { get; }

    /// <summary>Rebuild authoritative state inside every transaction attempt.</summary>
    public Func<MutationAttempt, CancellationToken, Task<Result<TState>>> ExecuteAsync { get; }

    /// <summary>Project committed state; this callback is never retried.</summary>
    public Func<TState, TOutcome> Complete { get; }

    /// <summary>Translate only recognized named business-key constraints; return null otherwise.</summary>
    public Func<Exception, ApplicationError?>? TranslateConstraint { get; init; }

    /// <summary>Prepare one required denial after cleanup, using captured authorized metadata.</summary>
    public Func<
        MutationAttempt,
        ApplicationError,
        CancellationToken,
        Task<AuditEventDraft?>
    >? PrepareDenialAsync { get; init; }
}
