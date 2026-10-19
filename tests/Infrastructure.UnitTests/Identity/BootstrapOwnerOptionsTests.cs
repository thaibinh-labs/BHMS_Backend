using BHMS_Backend.Infrastructure.Identity;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Infrastructure.UnitTests.Identity;

public class BootstrapOwnerOptionsTests
{
    [Test]
    public void DisabledSetupWithoutCredentialsShouldBeValid()
    {
        BootstrapOwnerOptions.AreValid(new BootstrapOwnerOptions()).ShouldBeTrue();
    }

    [Test]
    public void DisabledSetupShouldRejectCredentialsLeftInConfiguration()
    {
        BootstrapOwnerOptions
            .AreValid(
                new BootstrapOwnerOptions
                {
                    Email = "owner@local",
                    Password = "NotARealSecret1234!",
                }
            )
            .ShouldBeFalse();
    }

    [TestCase(null, "NotARealSecret1234!")]
    [TestCase("not-an-email", "NotARealSecret1234!")]
    [TestCase("owner@local", null)]
    public void EnabledSetupShouldRequireValidCompleteCredentials(string? email, string? password)
    {
        BootstrapOwnerOptions
            .AreValid(
                new BootstrapOwnerOptions
                {
                    Enabled = true,
                    Email = email,
                    Password = password,
                }
            )
            .ShouldBeFalse();
    }

    [Test]
    public void EnabledSetupWithCompleteCredentialsShouldBeValid()
    {
        BootstrapOwnerOptions
            .AreValid(
                new BootstrapOwnerOptions
                {
                    Enabled = true,
                    Email = "owner@example.test",
                    Password = "NotARealSecret1234!",
                }
            )
            .ShouldBeTrue();
    }
}
