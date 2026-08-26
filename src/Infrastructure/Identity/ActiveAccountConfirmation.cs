using Microsoft.AspNetCore.Identity;

namespace BHMS_Backend.Infrastructure.Identity;

internal sealed class ActiveAccountConfirmation : IUserConfirmation<ApplicationUser>
{
    public Task<bool> IsConfirmedAsync(
        UserManager<ApplicationUser> manager,
        ApplicationUser user)
    {
        return Task.FromResult(user.IsActive);
    }
}
