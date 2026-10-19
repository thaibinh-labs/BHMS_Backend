using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Users;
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
        if (errors.Any(error => error.Code is "DuplicateUserName" or "DuplicateEmail"))
        {
            return Result.Failure(UserAccountErrors.DuplicateLogin());
        }

        if (errors.Any(error => error.Code == "ConcurrencyFailure"))
        {
            return Result.Failure(UserAccountErrors.Concurrency());
        }

        var credentialFailure = errors.Any(error =>
            error.Code.StartsWith("Password", StringComparison.Ordinal)
        );
        return Result.Failure(
            UserAccountErrors.Validation(
                errors
                    .GroupBy(error => error.Code == "PasswordMismatch" ? "currentPassword" : field)
                    .ToDictionary(
                        group => group.Key,
                        group =>
                            group
                                .Select(error =>
                                    error.Code.StartsWith("Password", StringComparison.Ordinal)
                                        ? error.Description
                                        : "The supplied value is invalid."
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
