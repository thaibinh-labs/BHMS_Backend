using System.Globalization;
using BHMS_Backend.Application.Users.Messages;
using Microsoft.AspNetCore.Identity;

namespace BHMS_Backend.Infrastructure.Identity;

internal sealed class LocalizedIdentityErrorDescriber : IdentityErrorDescriber
{
    public override IdentityError PasswordMismatch()
    {
        var error = base.PasswordMismatch();
        error.Description = UserMessages.PasswordMismatch;
        return error;
    }

    public override IdentityError PasswordTooShort(int length)
    {
        var error = base.PasswordTooShort(length);
        error.Description = string.Format(
            CultureInfo.InvariantCulture,
            UserMessages.PasswordTooShort,
            length
        );
        return error;
    }

    public override IdentityError PasswordRequiresNonAlphanumeric()
    {
        var error = base.PasswordRequiresNonAlphanumeric();
        error.Description = UserMessages.PasswordRequiresNonAlphanumeric;
        return error;
    }

    public override IdentityError PasswordRequiresDigit()
    {
        var error = base.PasswordRequiresDigit();
        error.Description = UserMessages.PasswordRequiresDigit;
        return error;
    }

    public override IdentityError PasswordRequiresLower()
    {
        var error = base.PasswordRequiresLower();
        error.Description = UserMessages.PasswordRequiresLower;
        return error;
    }

    public override IdentityError PasswordRequiresUpper()
    {
        var error = base.PasswordRequiresUpper();
        error.Description = UserMessages.PasswordRequiresUpper;
        return error;
    }

    public override IdentityError PasswordRequiresUniqueChars(int uniqueChars)
    {
        var error = base.PasswordRequiresUniqueChars(uniqueChars);
        error.Description = string.Format(
            CultureInfo.InvariantCulture,
            UserMessages.PasswordRequiresUniqueChars,
            uniqueChars
        );
        return error;
    }
}
