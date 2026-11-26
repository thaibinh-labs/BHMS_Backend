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
    IDatabaseExceptionClassifier databaseExceptions,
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
            TranslateConstraint = exception =>
                operation.Action == AuditAction.CreateRole
                && databaseExceptions.IsUniqueConstraintViolation(
                    exception,
                    AccessConstraintNames.RoleNameUnique
                )
                    ? AccessErrors.DuplicateRole()
                    : null,
            PrepareDenialAsync = MutationAudit.PrepareDenialAsync,
        };
        return mutations.ExecuteAsync(execution, cancellationToken);

        async Task<Result<TOutcome>> MutateAsync(MutationAttempt attempt, CancellationToken token)
        {
            // Authority is read again inside the transaction, so no one loses access between the
            // pipeline check and the write.
            var authorization = authorize is null
                ? await RequireManagementAsync(
                    actorId,
                    propertyId,
                    operation.RequiredCapability!,
                    token
                )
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

    /// <summary>An Owner holding the capability, or a Property member holding it there.</summary>
    public async Task<Result<AuditActorSnapshot>> RequireManagementAsync(
        Guid actorId,
        Guid? propertyId,
        string capability,
        CancellationToken cancellationToken
    )
    {
        var global = await reader.GetAccessSnapshotAsync(actorId, cancellationToken);

        if (await reader.HasGlobalPropertyAccessAsync(actorId, cancellationToken))
        {
            return global.Capabilities.Contains(capability)
                ? Result<AuditActorSnapshot>.Success(global)
                : Result<AuditActorSnapshot>.Failure(AccessErrors.Forbidden());
        }

        if (propertyId is null)
        {
            return Result<AuditActorSnapshot>.Failure(
                AccessErrors.Forbidden(AuditReasonCode.GlobalPropertyScopeRequired)
            );
        }

        var access = await reader.GetPropertyAccessAsync(
            actorId,
            propertyId.Value,
            cancellationToken
        );
        if (access.IsFailure)
        {
            return Result<AuditActorSnapshot>.Failure(access.Error);
        }

        return access.Value.EffectiveCapabilities.Contains(capability)
            ? Result<AuditActorSnapshot>.Success(access.Value.ToAuditActor(actorId))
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
