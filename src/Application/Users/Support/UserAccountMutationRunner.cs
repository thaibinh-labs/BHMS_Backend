using ValidationException = BHMS_Backend.Application.Common.Exceptions.ValidationException;
using System.Runtime.ExceptionServices;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Users;

public sealed class UserAccountMutationRunner(
    IApplicationDbContext context,
    IUserAccountStore store,
    IAccessService accessService,
    IAuditService auditService,
    IDatabaseExceptionClassifier databaseExceptions)
{
    public async Task<T> RunAsync<T>(
        Guid actorId,
        Guid targetId,
        string action,
        bool selfService,
        Func<AuditActorSnapshot, Task<T>> change,
        CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            await using var transaction = await context.BeginSerializableTransactionAsync(cancellationToken);
            AuditActorSnapshot? actor = null;
            try
            {
                await store.LockAsync([actorId, targetId], cancellationToken);
                actor = await accessService.GetAccessSnapshotAsync(actorId, cancellationToken);
                if (selfService)
                {
                    var account = await store.GetAsync(actorId, cancellationToken);
                    if (account is not { IsActive: true })
                    {
                        throw new UnauthorizedAccessException();
                    }
                }
                else
                {
                    UserAccountPolicy.RequireOwner(
                        await accessService.HasGlobalPropertyAccessAsync(actorId, cancellationToken),
                        actor.Capabilities);
                }

                var result = await change(actor);
                await context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return result;
            }
            catch (Exception exception) when (databaseExceptions.IsSerializationFailure(exception)
                || databaseExceptions.IsDeadlock(exception))
            {
                await transaction.RollbackAsync(cancellationToken);
                store.ClearTracking();
                if (attempt == 3)
                {
                    throw;
                }
            }
            catch (Exception exception) when (IsExpectedRejection(exception))
            {
                await transaction.RollbackAsync(cancellationToken);
                await transaction.DisposeAsync();
                store.ClearTracking();
                actor ??= await accessService.GetAccessSnapshotAsync(actorId, cancellationToken);
                var failure = MapFailure(exception);
                await auditService.WriteDeniedAsync(new AuditEventDraft(
                    actor,
                    action,
                    selfService ? null : Capabilities.AccessUsersManage,
                    AuditResourceType.User,
                    targetId,
                    null,
                    null,
                    [],
                    DenialReason(exception, failure)), cancellationToken);
                ExceptionDispatchInfo.Capture(failure).Throw();
                throw;
            }
            catch
            {
                await transaction.RollbackAsync(cancellationToken);
                store.ClearTracking();
                throw;
            }
        }
        throw new InvalidOperationException("Account mutation retry loop exited unexpectedly.");
    }

    private bool IsExpectedRejection(Exception exception)
    {
        return exception is UserAccountRejection or ForbiddenAccessException or NotFoundException
            or ValidationException or ConflictException or DbUpdateConcurrencyException
            || databaseExceptions.IsUniqueConstraintViolation(exception, DatabaseConstraintNames.UserNameUnique);
    }

    private Exception MapFailure(Exception exception)
    {
        if (exception is UserAccountRejection rejection)
        {
            return rejection.Failure;
        }
        if (databaseExceptions.IsUniqueConstraintViolation(exception, DatabaseConstraintNames.UserNameUnique))
        {
            return new ConflictException(ConflictKind.Duplicate, "The login identifier is already in use.");
        }
        return exception is DbUpdateConcurrencyException
            ? new ConflictException(ConflictKind.Concurrency, "The account changed concurrently. Reload and retry.")
            : exception;
    }

    private static string DenialReason(Exception original, Exception failure)
    {
        if (original is UserAccountRejection rejection)
        {
            return rejection.ReasonCode;
        }
        return failure switch
        {
            ForbiddenAccessException => AuditReasonCode.MissingCapability,
            NotFoundException => AuditReasonCode.TargetNotFound,
            ConflictException { Kind: ConflictKind.Duplicate } => AuditReasonCode.UserDuplicateLogin,
            ConflictException { Kind: ConflictKind.Concurrency } => AuditReasonCode.UserConcurrencyConflict,
            IdentityValidationException { IsCredentialFailure: true } => AuditReasonCode.UserCredentialRejected,
            IdentityValidationException => AuditReasonCode.UserIdentityRejected,
            ValidationException validation when validation.Errors.Keys.Any(IsCredentialField)
                => AuditReasonCode.UserCredentialRejected,
            ValidationException validation when validation.Errors.Keys.Any(IsAssignmentField)
                => AuditReasonCode.InvalidAssignment,
            _ => AuditReasonCode.UserIdentityRejected
        };
    }

    private static bool IsCredentialField(string field)
    {
        return field is "currentPassword" or "newPassword" or "credentials.initialPassword";
    }

    private static bool IsAssignmentField(string field)
    {
        return field is "assignments" or "access.assignments" or "propertyId" or "roleId"
            or "extraCapabilities" or "isGlobalOwner";
    }
}
