using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Access.Messages;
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

        if (
            result.Errors.Any(error =>
                error.Code == nameof(IdentityErrorDescriber.DuplicateRoleName)
            )
        )
        {
            return Result.Failure(AccessErrors.DuplicateRole());
        }

        if (
            result.Errors.Any(error =>
                error.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure)
            )
        )
        {
            return Result.Failure(ApplicationErrors.Concurrency());
        }

        if (result.Errors.Any(error => error.Code == IdentityErrorCodes.ProtectedOwnerInvariant))
        {
            return Result.Failure(AccessErrors.ProtectedOwnerInvariant());
        }

        return Result.Failure(
            ApplicationErrors.Validation(AccessFields.Name, AccessMessages.InvalidRoleName)
        );
    }
}
