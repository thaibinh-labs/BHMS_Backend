using System.Linq.Expressions;

namespace BHMS_Backend.Infrastructure.Identity;

internal static class ApplicationUserNames
{
    /// <summary>The name shown for a user: the stored display name, else login, email or id.</summary>
    internal static readonly Expression<Func<ApplicationUser, string>> Shown = user =>
        user.DisplayName ?? user.UserName ?? user.Email ?? user.Id.ToString();

    private static readonly Func<ApplicationUser, string> s_shown = Shown.Compile();

    internal static string ShownName(this ApplicationUser user) => s_shown(user);
}
