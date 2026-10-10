using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Users;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace BHMS_Backend.Infrastructure.Identity;

public sealed class UserAccountStore(ApplicationDbContext context, UserManager<ApplicationUser> userManager)
    : IUserAccountStore
{
    public async Task LockAsync(IEnumerable<Guid> userIds, CancellationToken cancellationToken)
    {
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Account locks require an existing transaction.");
        }
        foreach (var userId in userIds.Distinct().Order())
        {
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM \"AspNetUsers\" WHERE \"Id\" = {userId} FOR UPDATE", cancellationToken);
        }
    }

    public async Task<UserAccountSnapshot?> GetAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await context.Users.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == userId, cancellationToken);

        if (user is null)
        {
            return null;
        }

        var login = user.UserName ?? user.Email ?? user.Id.ToString("D");

        return new UserAccountSnapshot(
            user.Id,
            login,
            user.DisplayName ?? login,
            user.IsActive,
            user.AccessVersion,
            user.CreatedAtUtc,
            user.CreatedByUserId,
            user.LastModifiedAtUtc,
            user.LastModifiedByUserId);
    }

    public async Task UpdateAsync(
        UserAccountSnapshot account,
        Guid expectedVersion,
        CancellationToken cancellationToken)
    {
        var user = await context.Users.SingleOrDefaultAsync(candidate => candidate.Id == account.Id, cancellationToken)
            ?? throw new NotFoundException("User", account.Id.ToString("D"));

        await context.Entry(user).ReloadAsync(cancellationToken);

        if (user.AccessVersion != expectedVersion)
        {
            throw new ConflictException(
                ConflictKind.Concurrency,
                "The account changed. Reload and retry.",
                user.AccessVersion.ToString("D"));
        }

        user.DisplayName = account.DisplayName;
        user.IsActive = account.IsActive;
        user.AccessVersion = account.AccessVersion;
        user.LastModifiedAtUtc = account.LastModifiedAtUtc;
        user.LastModifiedByUserId = account.LastModifiedByUserId;

        IdentityService.CheckResult(await userManager.UpdateAsync(user), "profile");
    }

    public void ClearTracking()
    {
        context.ChangeTracker.Clear();
    }
}
