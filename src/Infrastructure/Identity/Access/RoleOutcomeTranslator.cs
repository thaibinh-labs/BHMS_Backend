using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using Microsoft.AspNetCore.Identity;

namespace BHMS_Backend.Infrastructure.Identity;

public static class RoleOutcomeTranslator
{
    public static Result Translate(IdentityResult result)
    {
        if (result.Succeeded)
        {
            return Result.Success();
        }

        if (result.Errors.Any(error => error.Code == "DuplicateRoleName"))
        {
            return Result.Failure(AccessErrors.DuplicateRole());
        }

        if (result.Errors.Any(error => error.Code == "ConcurrencyFailure"))
        {
            return Result.Failure(AccessErrors.Concurrency("The role changed. Reload and retry."));
        }

        if (result.Errors.Any(error => error.Code == "ProtectedOwnerInvariant"))
        {
            return Result.Failure(
                ApplicationErrors.Lifecycle(
                    "The protected Owner must remain active and retain critical administration capabilities.",
                    AuditReasonCode.ProtectedOwner
                )
            );
        }

        return Result.Failure(ApplicationErrors.Validation("name", "The role name is invalid."));
    }
}
