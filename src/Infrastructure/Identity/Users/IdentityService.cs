using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Users;
using Microsoft.AspNetCore.Identity;

namespace BHMS_Backend.Infrastructure.Identity;

public sealed class IdentityService(UserManager<ApplicationUser> userManager) : IIdentityService
{
    public async Task<string?> GetUserNameAsync(Guid userId)
    {
        var user = await userManager.FindByIdAsync(userId.ToString("D"));
        return user?.UserName;
    }

    public async Task<Result> CreateInactiveUserAsync(
        NewIdentityAccount account,
        string initialPassword,
        CancellationToken cancellationToken
    )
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
            LastModifiedByUserId = account.ActorId,
        };
        return IdentityOutcomeTranslator.Translate(
            await userManager.CreateAsync(user, initialPassword),
            UserAccountFields.Create.InitialPassword
        );
    }

    public async Task<Result> ResetPasswordAsync(
        Guid userId,
        string newPassword,
        CancellationToken cancellationToken
    )
    {
        var target = await GetUserAsync(userId, cancellationToken);
        if (target is null)
        {
            return Result.Failure(UserAccountErrors.NotFound(userId));
        }

        var user = target;
        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        return IdentityOutcomeTranslator.Translate(
            await userManager.ResetPasswordAsync(user, token, newPassword),
            UserAccountFields.NewPassword
        );
    }

    public async Task<Result> ChangePasswordAsync(
        Guid userId,
        string currentPassword,
        string newPassword,
        CancellationToken cancellationToken
    )
    {
        var target = await GetUserAsync(userId, cancellationToken);
        if (target is null)
        {
            return Result.Failure(UserAccountErrors.NotFound(userId));
        }

        var user = target;
        return IdentityOutcomeTranslator.Translate(
            await userManager.ChangePasswordAsync(user, currentPassword, newPassword),
            UserAccountFields.NewPassword
        );
    }

    public async Task<Result> InvalidateSessionsAsync(
        Guid userId,
        CancellationToken cancellationToken
    )
    {
        var target = await GetUserAsync(userId, cancellationToken);
        if (target is null)
        {
            return Result.Failure(UserAccountErrors.NotFound(userId));
        }

        var user = target;
        return IdentityOutcomeTranslator.Translate(
            await userManager.UpdateSecurityStampAsync(user),
            UserAccountFields.AccessVersion
        );
    }

    private async Task<ApplicationUser?> GetUserAsync(
        Guid userId,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        return await userManager.FindByIdAsync(userId.ToString("D"));
    }
}
