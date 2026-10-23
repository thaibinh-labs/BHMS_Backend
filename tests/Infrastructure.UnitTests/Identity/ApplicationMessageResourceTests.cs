using System.Globalization;
using BHMS_Backend.Application.Access.Messages;
using BHMS_Backend.Application.Users.Messages;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Infrastructure.UnitTests.Identity;

public sealed class ApplicationMessageResourceTests
{
    [TestCase("en")]
    [TestCase("vi-VN")]
    public void AdapterFacingMessagesShouldResolveFromTheApplicationAssembly(string culture)
    {
        var originalCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            UserMessages.InvalidIdentityValue.ShouldBe("The supplied value is invalid.");
            AccessMessages.InvalidRoleName.ShouldBe("The role name is invalid.");
            AccessMessages.ProtectedOwnerRoleChange.ShouldBe(
                "The protected Owner role cannot be renamed, disabled, or unprotected."
            );
        }
        finally
        {
            CultureInfo.CurrentUICulture = originalCulture;
        }
    }
}
