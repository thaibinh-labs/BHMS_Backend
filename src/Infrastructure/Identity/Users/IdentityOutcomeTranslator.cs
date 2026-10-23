using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Users;
using BHMS_Backend.Application.Users.Messages;
using Microsoft.AspNetCore.Identity;

namespace BHMS_Backend.Infrastructure.Identity;

public static class IdentityOutcomeTranslator
{
    public static Result Translate(IdentityResult result, string field)
    {
        if (result.Succeeded)
        {
            return Result.Success();
        }

        var errors = result.Errors.ToArray();
        if (
            errors.Any(error =>
                error.Code
                    is nameof(IdentityErrorDescriber.DuplicateUserName)
                        or nameof(IdentityErrorDescriber.DuplicateEmail)
            )
        )
        {
            return Result.Failure(UserAccountErrors.DuplicateLogin());
        }

        if (errors.Any(error => error.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure)))
        {
            return Result.Failure(ApplicationErrors.Concurrency());
        }

        var credentialFailure = errors.Any(error =>
            error.Code.StartsWith(IdentityErrorCodes.PasswordPrefix, StringComparison.Ordinal)
        );
        return Result.Failure(
            ApplicationErrors.Validation(
                errors
                    .GroupBy(error =>
                        error.Code == nameof(IdentityErrorDescriber.PasswordMismatch)
                            ? UserAccountFields.CurrentPassword
                            : field
                    )
                    .ToDictionary(
                        group => group.Key,
                        group =>
                            group
                                .Select(error =>
                                    error.Code.StartsWith(
                                        IdentityErrorCodes.PasswordPrefix,
                                        StringComparison.Ordinal
                                    )
                                        ? error.Description
                                        : UserMessages.InvalidIdentityValue
                                )
                                .ToArray()
                    ),
                credentialFailure
                    ? AuditReasonCode.UserCredentialRejected
                    : AuditReasonCode.UserIdentityRejected
            )
        );
    }
}
