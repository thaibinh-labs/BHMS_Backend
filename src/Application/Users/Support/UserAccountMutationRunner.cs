using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Users;

public sealed class UserAccountMutationRunner(
    IApplicationDbContext context,
    IUserAccountStore store,
    IAccessService accessService,
    IAuditService auditService,
    IDatabaseExceptionClassifier databaseExceptions
)
{
    public async Task<TOutcome> RunAsync<TOutcome>(
        Guid actorId,
        Guid targetId,
        AuditOperationDefinition operation,
        bool selfService,
        Func<AuditActorSnapshot, Task<TOutcome>> change,
        CancellationToken cancellationToken
    )
        where TOutcome : IApplicationResult<TOutcome>
    {
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            await using var transaction = await context.BeginSerializableTransactionAsync(
                cancellationToken
            );
            AuditActorSnapshot? actor = null;
            var rejecting = false;
            try
            {
                await store.LockAsync([actorId, targetId], cancellationToken);
                actor = await accessService.GetAccessSnapshotAsync(actorId, cancellationToken);
                Result authorization;
                if (selfService)
                {
                    var account = await store.GetAsync(actorId, cancellationToken);
                    authorization = account is { IsActive: true }
                        ? Result.Success()
                        : Result.Failure(ApplicationErrors.Unauthenticated());
                }
                else
                {
                    authorization = UserAccountPolicy.RequireOwner(
                        await accessService.HasGlobalPropertyAccessAsync(
                            actorId,
                            cancellationToken
                        ),
                        actor.Capabilities
                    );
                }
                if (authorization.IsFailure)
                {
                    return await RejectAsync(authorization.Error);
                }

                var result = await change(actor);
                if (result.IsFailure)
                {
                    return await RejectAsync(result.Error);
                }

                await context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return result;
            }
            catch (Exception exception)
                when (!rejecting
                    && (
                        databaseExceptions.IsSerializationFailure(exception)
                        || databaseExceptions.IsDeadlock(exception)
                    )
                )
            {
                await transaction.RollbackAsync(cancellationToken);
                store.ClearTracking();
                if (attempt == 3)
                {
                    throw;
                }
            }
            catch (Exception exception)
                when (!rejecting
                    && (
                        exception is DbUpdateConcurrencyException
                        || databaseExceptions.IsUniqueConstraintViolation(
                            exception,
                            DatabaseConstraintNames.UserNameUnique
                        )
                    )
                )
            {
                return await RejectAsync(
                    exception is DbUpdateConcurrencyException
                        ? UserAccountErrors.Concurrency()
                        : UserAccountErrors.DuplicateLogin()
                );
            }
            catch when (!rejecting)
            {
                await transaction.RollbackAsync(cancellationToken);
                store.ClearTracking();
                throw;
            }

            async Task<TOutcome> RejectAsync(ApplicationError error)
            {
                // Cleanup/audit faults must escape without being retried or reclassified.
                rejecting = true;
                await transaction.RollbackAsync(cancellationToken);
                await transaction.DisposeAsync();
                store.ClearTracking();
                if (error.DenialReasonCode is { } reason)
                {
                    actor ??= await accessService.GetAccessSnapshotAsync(
                        actorId,
                        cancellationToken
                    );
                    await auditService.WriteDeniedAsync(
                        AuditEventFactory.Denied(operation, actor, targetId, null, reason),
                        cancellationToken
                    );
                }
                return TOutcome.Failure(error);
            }
        }
        throw new InvalidOperationException("Account mutation retry loop exited unexpectedly.");
    }
}
