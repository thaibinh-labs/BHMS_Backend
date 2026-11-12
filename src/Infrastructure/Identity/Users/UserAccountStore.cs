using AutoMapper;
using AutoMapper.QueryableExtensions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Users;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace BHMS_Backend.Infrastructure.Identity;

public sealed class UserAccountStore(
    ApplicationDbContext context,
    UserManager<ApplicationUser> userManager,
    IMapper mapper
) : IUserAccountStore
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
                $"SELECT 1 FROM \"AspNetUsers\" WHERE \"Id\" = {userId} FOR UPDATE",
                cancellationToken
            );
        }
    }

    public async Task<UserAccountSnapshot?> GetAsync(
        Guid userId,
        CancellationToken cancellationToken
    )
    {
        return await context
            .Users.AsNoTracking()
            .Where(candidate => candidate.Id == userId)
            .ProjectTo<UserAccountSnapshot>(mapper.ConfigurationProvider)
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<Result> UpdateAsync(
        UserAccountSnapshot account,
        Guid expectedVersion,
        CancellationToken cancellationToken
    )
    {
        var user = await context.Users.SingleOrDefaultAsync(
            candidate => candidate.Id == account.Id,
            cancellationToken
        );
        if (user is null)
        {
            return Result.Failure(UserAccountErrors.NotFound(account.Id));
        }

        await context.Entry(user).ReloadAsync(cancellationToken);

        if (user.AccessVersion != expectedVersion)
        {
            return Result.Failure(UserAccountErrors.Concurrency());
        }

        // The snapshot shows a fallback when no name is stored; writing it back would turn the
        // fallback into a stored name on every status or password change.
        var shownName = user.DisplayName ?? user.UserName ?? user.Email ?? user.Id.ToString("D");
        if (account.DisplayName != shownName)
        {
            user.DisplayName = account.DisplayName;
        }
        user.IsActive = account.IsActive;
        user.AccessVersion = account.AccessVersion;
        user.LastModifiedAtUtc = account.LastModifiedAtUtc;
        user.LastModifiedByUserId = account.LastModifiedByUserId;

        return IdentityOutcomeTranslator.Translate(
            await userManager.UpdateAsync(user),
            UserAccountFields.Profile
        );
    }
}
