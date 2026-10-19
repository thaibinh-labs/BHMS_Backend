using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Infrastructure.Data;

namespace BHMS_Backend.Infrastructure.Identity;

// A capability or a custom role never establishes protected Owner status.
internal static class ProtectedOwnerResolver
{
    internal static IQueryable<ApplicationUserRole> Assignments(ApplicationDbContext context) =>
        from assignment in context.UserRoles
        join role in context.Roles on assignment.RoleId equals role.Id
        where
            assignment.IsActive
            && role.IsActive
            && role.IsDefault
            && role.IsProtected
            && role.PropertyId == null
            && role.Name == Roles.Owner
        select assignment;

    internal static IQueryable<ApplicationUser> ActiveUsers(ApplicationDbContext context) =>
        from user in context.Users
        join assignment in Assignments(context) on user.Id equals assignment.UserId
        where user.IsActive
        select user;
}
