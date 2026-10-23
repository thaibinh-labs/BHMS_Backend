using BHMS_Backend.Application.Access.Messages;
using BHMS_Backend.Domain.Constants;
using Microsoft.AspNetCore.Identity;

namespace BHMS_Backend.Infrastructure.Identity;

internal sealed class ProtectedRoleValidator : IRoleValidator<ApplicationRole>
{
    public Task<IdentityResult> ValidateAsync(
        RoleManager<ApplicationRole> manager,
        ApplicationRole role
    )
    {
        if (!role.IsProtected)
        {
            return Task.FromResult(IdentityResult.Success);
        }

        var isValidOwner =
            role.IsDefault
            && role.IsActive
            && manager.NormalizeKey(role.Name) == manager.NormalizeKey(Roles.Owner);

        return Task.FromResult(
            isValidOwner
                ? IdentityResult.Success
                : IdentityResult.Failed(
                    new IdentityError
                    {
                        Code = IdentityErrorCodes.ProtectedOwnerInvariant,
                        Description = AccessMessages.ProtectedOwnerRoleChange,
                    }
                )
        );
    }
}
