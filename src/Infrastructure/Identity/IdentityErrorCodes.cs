using Microsoft.AspNetCore.Identity;

namespace BHMS_Backend.Infrastructure.Identity;

public static class IdentityErrorCodes
{
    public const string ProtectedOwnerInvariant = "ProtectedOwnerInvariant";
    public const string PasswordPrefix = "Password";

    internal static bool HasSafePasswordDescription(string code) =>
        code
            is nameof(IdentityErrorDescriber.PasswordMismatch)
                or nameof(IdentityErrorDescriber.PasswordTooShort)
                or nameof(IdentityErrorDescriber.PasswordRequiresNonAlphanumeric)
                or nameof(IdentityErrorDescriber.PasswordRequiresDigit)
                or nameof(IdentityErrorDescriber.PasswordRequiresLower)
                or nameof(IdentityErrorDescriber.PasswordRequiresUpper)
                or nameof(IdentityErrorDescriber.PasswordRequiresUniqueChars);
}
