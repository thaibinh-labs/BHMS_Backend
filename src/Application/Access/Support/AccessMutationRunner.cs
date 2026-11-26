using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Access;

/// <summary>
/// Runs an access change in one transaction: re-checks the actor's authority, captures the audit
/// operation, and maps a stale revision to the audited concurrency denial.
/// </summary>
public sealed class AccessMutationRunner(
    IAccessReader reader,
    IAuditService auditService,
    MutationExecutor mutations
)
{
    /// <summary>Runs the change; an <c>authorize</c> callback replaces the management check when an operation needs more.</summary>
    public Task<TOutcome> RunAsync<TOutcome>(
        Guid actorId,
        Guid? propertyId,
        AuditOperationDefinition operation,
        Guid? resourceId,
        Func<AuditActorSnapshot, Task<TOutcome>> change,
        CancellationToken cancellationToken,
        Func<Task<Result<AuditActorSnapshot>>>? authorize = null
    )
        where TOutcome : IApplicationResult<TOutcome>
    {
        var execution = new MutationExecution<TOutcome, TOutcome>(
            MutationProfile.Access,
            MutateAsync,
            outcome => outcome
        )
        {
            PrepareDenialAsync = MutationAudit.PrepareDenialAsync,
        };
        return mutations.ExecuteAsync(execution, cancellationToken);

        async Task<Result<TOutcome>> MutateAsync(MutationAttempt attempt, CancellationToken token)
        {
            // Authority is read again inside the transaction, so no one loses access between the
            // pipeline check and the write.
            var authorization = authorize is null
                ? await RequireManagementAsync(actorId, operation.RequiredCapability!, token)
                : await authorize();
            if (authorization.IsFailure)
            {
                if (authorization.Error.DenialReasonCode is not null)
                {
                    // Capture the actor before rollback; preserve visibility checks before write authorization.
                    var deniedActor = await reader.GetAccessSnapshotAsync(actorId, token);
                    MutationAudit.Capture(attempt, operation, deniedActor, resourceId, propertyId);
                }
                return Result<TOutcome>.Failure(authorization.Error);
            }
            var actor = authorization.Value;
            MutationAudit.Capture(attempt, operation, actor, resourceId, propertyId);
            var result = await change(actor);
            if (result.IsFailure)
            {
                // The Identity translator and database classifier return neutral technical conflicts.
                return
                    result.Error.Kind == ApplicationErrorKind.Concurrency
                    && result.Error.DenialReasonCode == AuditReasonCode.AccessConcurrencyConflict
                    ? attempt.RejectStaleRevision<TOutcome>(
                        AuditReasonCode.AccessConcurrencyConflict
                    )
                    : Result<TOutcome>.Failure(result.Error);
            }
            return Result<TOutcome>.Success(result);
        }
    }

    /// <summary>Access and accounts are administered by an Owner holding the capability.</summary>
    public async Task<Result<AuditActorSnapshot>> RequireManagementAsync(
        Guid actorId,
        string capability,
        CancellationToken cancellationToken
    )
    {
        if (!await reader.HasGlobalPropertyAccessAsync(actorId, cancellationToken))
        {
            return Result<AuditActorSnapshot>.Failure(
                AccessErrors.Forbidden(AuditReasonCode.GlobalPropertyScopeRequired)
            );
        }
        var owner = await reader.GetAccessSnapshotAsync(actorId, cancellationToken);
        return owner.Capabilities.Contains(capability)
            ? Result<AuditActorSnapshot>.Success(owner)
            : Result<AuditActorSnapshot>.Failure(AccessErrors.Forbidden());
    }

    public void StageSucceeded(
        AuditActorSnapshot actor,
        AuditOperationDefinition operation,
        Guid id,
        Guid? propertyId,
        IReadOnlyCollection<AuditFieldChange> changes
    ) =>
        auditService.StageSucceeded(
            AuditEventFactory.Succeeded(operation, actor, id, propertyId, changes)
        );

    /// <summary>Audit values are canonical, so an equal before and after means nothing changed.</summary>
    public static bool HasChanges(IEnumerable<AuditFieldChange> changes) =>
        changes.Any(change => change.Before != change.After);
}
