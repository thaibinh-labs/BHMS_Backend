using System.Globalization;
using System.Reflection;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Infrastructure.UnitTests.Identity;

public sealed class IdentitySetupDiagnosticsTests
{
    [TestCase("en")]
    [TestCase("vi")]
    public void SetupFailureShouldContainOnlyOrderedCodesAndInvariantOperation(string language)
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
            var describe = LocalizedIdentityErrorDescriberTests.CreateDescriber();
            var result = IdentityResult.Failed(
                describe.PasswordTooShort(12),
                describe.PasswordMismatch()
            );
            var method = typeof(ApplicationDbContextInitialiser).GetMethod(
                "EnsureSucceeded",
                BindingFlags.NonPublic | BindingFlags.Static
            )!;
            var invocation = Should.Throw<TargetInvocationException>(() =>
                method.Invoke(null, [result, "create configured account"])
            );
            invocation
                .InnerException.ShouldBeOfType<InvalidOperationException>()
                .Message.ShouldBe(
                    "Identity setup failed while attempting to create configured account. PasswordMismatch, PasswordTooShort"
                );
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
