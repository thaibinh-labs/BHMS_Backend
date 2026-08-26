using System.Data;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Models;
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

    public IdentityService(
        UserManager<ApplicationUser> userManager,
        ApplicationDbContext context)
    {
        _userManager = userManager;
        _context = context;
    }

    public async Task<string?> GetUserNameAsync(string userId)
    {
        var user = await _userManager.FindByIdAsync(userId);

        return user?.UserName;
    }

    public async Task<Result> SetActiveAsync(string userId, bool isActive)
    {
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(
                IsolationLevel.Serializable);

            try
            {
                var user = await _userManager.FindByIdAsync(userId);
                if (user is null)
                {
                    return Result.Failure(["User account was not found."]);
                }

                if (user.IsActive == isActive)
                {
                    return Result.Success();
                }

                if (!isActive
                    && await HasActiveProtectedOwnerAssignmentAsync(user.Id)
                    && await CountActiveOwnersAsync() <= 1)
                {
                    return Result.Failure([LastActiveOwnerError]);
                }

                user.IsActive = isActive;
                var result = await _userManager.UpdateSecurityStampAsync(user);
                if (!result.Succeeded)
                {
                    return result.ToApplicationResult();
                }

                await transaction.CommitAsync();
                return Result.Success();
            }
            catch (Exception exception) when (IsSerializationFailure(exception))
            {
                await transaction.RollbackAsync();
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

    private Task<bool> HasActiveProtectedOwnerAssignmentAsync(string userId)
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
