using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Users;
using FluentValidation.Results;
using Microsoft.AspNetCore.Identity;

namespace BHMS_Backend.Infrastructure.Identity;

public sealed class IdentityService(UserManager<ApplicationUser> userManager) : IIdentityService
{
    public async Task<string?> GetUserNameAsync(Guid userId)
    {
        var user = await userManager.FindByIdAsync(userId.ToString("D"));
        return user?.UserName;
    }

    public async Task CreateInactiveUserAsync(
        NewIdentityAccount account,
        string initialPassword,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = new ApplicationUser
        {
            Id = account.Id,
            UserName = account.LoginIdentifier,
            Email = account.LoginIdentifier,
            DisplayName = account.DisplayName,
            IsActive = false,
            CreatedAtUtc = account.CreatedAtUtc,
            CreatedByUserId = account.ActorId,
            LastModifiedAtUtc = account.CreatedAtUtc,
            LastModifiedByUserId = account.ActorId
        };
        CheckResult(await userManager.CreateAsync(user, initialPassword), "credentials.initialPassword");
    }

    public async Task ResetPasswordAsync(Guid userId, string newPassword, CancellationToken cancellationToken)
    {
        var user = await GetRequiredUserAsync(userId, cancellationToken);
        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        CheckResult(await userManager.ResetPasswordAsync(user, token, newPassword), "newPassword");
    }

    public async Task ChangePasswordAsync(
        Guid userId,
        string currentPassword,
        string newPassword,
        CancellationToken cancellationToken)
    {
        var user = await GetRequiredUserAsync(userId, cancellationToken);
        CheckResult(await userManager.ChangePasswordAsync(user, currentPassword, newPassword), "newPassword");
    }

    public async Task InvalidateSessionsAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await GetRequiredUserAsync(userId, cancellationToken);
        CheckResult(await userManager.UpdateSecurityStampAsync(user), "accessVersion");
    }

    private async Task<ApplicationUser> GetRequiredUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return await userManager.FindByIdAsync(userId.ToString("D"))
            ?? throw new NotFoundException("User", userId.ToString("D"));
    }

    internal static void CheckResult(IdentityResult result, string field)
    {
        if (result.Succeeded)
        {
            return;
        }
        if (result.Errors.Any(error => error.Code is "DuplicateUserName" or "DuplicateEmail"))
        {
            throw new ConflictException(ConflictKind.Duplicate, "The login identifier is already in use.");
        }
        if (result.Errors.Any(error => error.Code == "ConcurrencyFailure"))
        {
            throw new ConflictException(
                ConflictKind.Concurrency, "The account changed concurrently. Reload and retry.");
        }

        throw new IdentityValidationException(result.Errors.Select(error => new ValidationFailure(
            error.Code == "PasswordMismatch" ? "currentPassword" : field,
            error.Code.StartsWith("Password", StringComparison.Ordinal)
                ? error.Description
                : "The supplied value is invalid.")),
            result.Errors.Any(error => error.Code.StartsWith("Password", StringComparison.Ordinal)));
    }
}
