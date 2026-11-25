using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Users;

public sealed class UserAccountMutationRunner(
    IUserAccountStore store,
    IAccessService accessService,
    IDatabaseExceptionClassifier databaseExceptions,
    MutationExecutor mutations
)
{
    public Task<TOutcome> RunAsync<TOutcome>(
        Guid actorId,
        Guid targetId,
        AuditOperationDefinition operation,
        bool selfService,
        Func<AuditActorSnapshot, Task<TOutcome>> change,
        CancellationToken cancellationToken
    )
        where TOutcome : IApplicationResult<TOutcome>
    {
        var execution = new MutationExecution<TOutcome, TOutcome>(
            MutationProfile.Users,
            MutateAsync,
            outcome => outcome
        )
        {
            TranslateConstraint = exception =>
                databaseExceptions.IsUniqueConstraintViolation(
                    exception,
                    AccessConstraintNames.UserNameUnique
                )
                    ? UserAccountErrors.DuplicateLogin()
                    : null,
            PrepareDenialAsync = MutationAudit.PrepareDenialAsync,
        };
        return mutations.ExecuteAsync(execution, cancellationToken);

        async Task<Result<TOutcome>> MutateAsync(MutationAttempt attempt, CancellationToken token)
        {
            await store.LockAsync([actorId, targetId], token);
            var actor = await accessService.GetAccessSnapshotAsync(actorId, token);
            MutationAudit.Capture(attempt, operation, actor, targetId, null);
            Result authorization;
            if (selfService)
            {
                var account = await store.GetAsync(actorId, token);
                authorization = account is { IsActive: true }
                    ? Result.Success()
                    : Result.Failure(ApplicationErrors.Unauthenticated());
            }
            else
            {
                authorization = UserAccountPolicy.RequireOwner(
                    await accessService.HasGlobalPropertyAccessAsync(actorId, token),
                    actor.Capabilities
                );
            }
            if (authorization.IsFailure)
            {
                return Result<TOutcome>.Failure(authorization.Error);
            }
            var result = await change(actor);
            if (result.IsFailure)
            {
                // Only explicit revision guards carry this business reason; provider conflicts do not.
                return
                    result.Error.Kind == ApplicationErrorKind.Concurrency
                    && result.Error.DenialReasonCode == AuditReasonCode.UserConcurrencyConflict
                    ? attempt.RejectStaleRevision<TOutcome>(AuditReasonCode.UserConcurrencyConflict)
                    : Result<TOutcome>.Failure(result.Error);
            }
            return Result<TOutcome>.Success(result);
        }
    }
}
