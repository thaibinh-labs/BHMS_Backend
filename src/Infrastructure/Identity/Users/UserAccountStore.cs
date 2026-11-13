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
    public Task LockAsync(IEnumerable<Guid> userIds, CancellationToken cancellationToken) =>
        context.LockAsync<ApplicationUser>(userIds, write: true, cancellationToken);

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
        if (account.DisplayName != user.ShownName())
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
