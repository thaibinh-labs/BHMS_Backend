using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Users;

internal static class UserAccountDocuments
{
    internal static async Task<UserAccountSnapshot> TargetAsync(
        IUserAccountStore store,
        Guid userId,
        Guid? expectedVersion,
        CancellationToken cancellationToken)
    {
        var account = await store.GetAsync(userId, cancellationToken)
            ?? throw new NotFoundException("User", userId.ToString("D"));
        if (expectedVersion is { } version && version != account.AccessVersion)
        {
            throw new ConflictException(
                ConflictKind.Concurrency,
                "The account changed. Reload and retry.",
                account.AccessVersion.ToString("D"));
        }
        return account;
    }

    internal static async Task<UserAccountDocument> ReadAsync(
        IUserAccountStore store,
        IAccessService accessService,
        Guid actorId,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var account = await TargetAsync(store, userId, null, cancellationToken);
        var access = await accessService.GetUserAccessAsync(actorId, userId, cancellationToken);

        return new UserAccountDocument(
            account.Id,
            account.LoginIdentifier,
            account.DisplayName,
            account.IsActive,
            access.IsGlobalOwner,
            account.AccessVersion,
            access.Assignments,
            account.CreatedAtUtc,
            account.CreatedByUserId,
            account.LastModifiedAtUtc,
            account.LastModifiedByUserId);
    }

    internal static UserAccountSnapshot Touch(UserAccountSnapshot account, Guid actorId, TimeProvider clock)
    {
        return account with
        {
            AccessVersion = Guid.NewGuid(),
            LastModifiedAtUtc = clock.GetUtcNow(),
            LastModifiedByUserId = actorId
        };
    }

    internal static void StageAudit(
        IAuditService audit,
        AuditActorSnapshot actor,
        string action,
        Guid userId,
        string? reason,
        IReadOnlyCollection<AuditFieldChange> changes)
    {
        audit.StageSucceeded(new AuditEventDraft(
            actor,
            action,
            action == AuditAction.ChangeUserPassword ? null : Capabilities.AccessUsersManage,
            AuditResourceType.User,
            userId,
            null,
            action == AuditAction.CreateUser ? $"user-onboarding:{userId:D}" : null,
            changes,
            BusinessReason: reason));
    }
}
