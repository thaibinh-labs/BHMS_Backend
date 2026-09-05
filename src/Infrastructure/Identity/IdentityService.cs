using System.Data;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Models;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BHMS_Backend.Infrastructure.Identity;

public class IdentityService : IIdentityService
{
    public const string LastActiveOwnerError = "At least one active Owner must remain.";

    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ApplicationDbContext _context;
    private readonly IAccessService _accessService;
    private readonly IAuditService _auditService;

    public IdentityService(
        UserManager<ApplicationUser> userManager,
        ApplicationDbContext context,
        IAccessService accessService,
        IAuditService auditService)
    {
        _userManager = userManager;
        _context = context;
        _accessService = accessService;
        _auditService = auditService;
    }

    public async Task<string?> GetUserNameAsync(Guid userId)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString("D"));

        return user?.UserName;
    }

    public async Task<Result> SetActiveAsync(
        Guid actorUserId,
        Guid userId,
        bool isActive,
        CancellationToken cancellationToken = default)
    {
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(
                IsolationLevel.Serializable,
                cancellationToken);

            try
            {
                var actor = await _accessService.GetAccessSnapshotAsync(
                    actorUserId,
                    cancellationToken);
                if (!actor.Capabilities.Contains(Capabilities.AccessUsersManage))
                {
                    var denial = Result.Failure(
                        AuditReasonCode.MissingCapability,
                        ["The actor lacks the capability to manage User access."]);
                    await transaction.RollbackAsync(cancellationToken);
                    await WriteDeniedAsync(actor, userId, denial.ErrorCode!, cancellationToken);
                    return denial;
                }

                var user = await _userManager.FindByIdAsync(userId.ToString("D"));
                if (user is null)
                {
                    var denial = Result.Failure(
                        AuditReasonCode.TargetNotFound,
                        ["User account was not found."]);
                    await transaction.RollbackAsync(cancellationToken);
                    await WriteDeniedAsync(actor, userId, denial.ErrorCode!, cancellationToken);
                    return denial;
                }

                if (user.IsActive == isActive)
                {
                    return Result.Success();
                }

                if (!isActive
                    && await HasActiveProtectedOwnerAssignmentAsync(user.Id)
                    && await CountActiveOwnersAsync() <= 1)
                {
                    var denial = Result.Failure(
                        AuditReasonCode.LastActiveOwner,
                        [LastActiveOwnerError]);
                    await transaction.RollbackAsync(cancellationToken);
                    await WriteDeniedAsync(actor, userId, denial.ErrorCode!, cancellationToken);
                    return denial;
                }

                var before = user.IsActive;
                user.IsActive = isActive;
                var result = await _userManager.UpdateSecurityStampAsync(user);
                if (!result.Succeeded)
                {
                    return result.ToApplicationResult();
                }

                _auditService.StageSucceeded(new AuditEventDraft(
                    actor,
                    AuditAction.SetUserStatus,
                    Capabilities.AccessUsersManage,
                    AuditResourceType.User,
                    userId,
                    null,
                    null,
                    [new AuditFieldChange("IsActive", before.ToString(), isActive.ToString())]));
                await _context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return Result.Success();
            }
            catch (Exception exception) when (IsSerializationFailure(exception))
            {
                // await using disposes the transaction before the next attempt,
                // including when PostgreSQL has already aborted it during commit.
                _context.ChangeTracker.Clear();

                if (attempt == 3)
                {
                    return Result.Failure([
                        "The account status changed concurrently. Retry the operation.",
                    ]);
                }
            }
        }

        throw new InvalidOperationException("Account status retry loop exited unexpectedly.");
    }

    private Task WriteDeniedAsync(
        AuditActorSnapshot actor,
        Guid userId,
        string reasonCode,
        CancellationToken cancellationToken)
    {
        return _auditService.WriteDeniedAsync(new AuditEventDraft(
            actor,
            AuditAction.SetUserStatus,
            Capabilities.AccessUsersManage,
            AuditResourceType.User,
            userId,
            null,
            null,
            Array.Empty<AuditFieldChange>(),
            reasonCode), cancellationToken);
    }

    private async Task<int> CountActiveOwnersAsync()
    {
        return await (
            from user in _context.Users
            join userRole in _context.UserRoles on user.Id equals userRole.UserId
            join role in _context.Roles on userRole.RoleId equals role.Id
            where user.IsActive
                && userRole.IsActive
                && role.IsActive
                && role.IsProtected
            select user.Id)
            .Distinct()
            .CountAsync();
    }

    private Task<bool> HasActiveProtectedOwnerAssignmentAsync(Guid userId)
    {
        return (
            from userRole in _context.UserRoles
            join role in _context.Roles on userRole.RoleId equals role.Id
            where userRole.UserId == userId
                && userRole.IsActive
                && role.IsActive
                && role.IsProtected
            select userRole.UserId)
            .AnyAsync();
    }

    private static bool IsSerializationFailure(Exception exception)
    {
        return exception is PostgresException { SqlState: PostgresErrorCodes.SerializationFailure }
            || (exception.InnerException is not null
                && IsSerializationFailure(exception.InnerException));
    }
}
