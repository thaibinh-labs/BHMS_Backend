using BHMS_Backend.Application.Users;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Users;

public sealed class UserAccountValidationTests
{
    private static CreateUserAccountCommand ValidRequest() =>
        new(
            new UserProfile(" Person@example.com ", " Nguyễn Bình "),
            new InitialCredentials(" Secret with spaces "),
            new InitialUserAccess(true, []),
            " Onboarding "
        );

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    [TestCase("Name\nInjected")]
    public void DisplayNameShouldRejectMissingOrControlCharacters(string? value)
    {
        var command = new UpdateUserAccountCommand(
            Guid.NewGuid(),
            Guid.NewGuid(),
            value!,
            "Correction"
        );
        var result = new UpdateUserAccountCommandValidator().Validate(command);
        result.Errors.ShouldContain(error => error.PropertyName == "displayName");
    }

    [Test]
    public void ProfileShouldAcceptTrimmedUnicodeAndPreserveTheOriginalInput()
    {
        var command = ValidRequest();
        new CreateUserAccountCommandValidator().Validate(command).IsValid.ShouldBeTrue();
        command.Profile.DisplayName.ShouldBe(" Nguyễn Bình ");
        command.Profile.LoginIdentifier.ShouldBe(" Person@example.com ");
        command.Credentials.InitialPassword.ShouldBe(" Secret with spaces ");
    }

    [TestCase(200, true)]
    [TestCase(201, false)]
    public void DisplayNameShouldEnforceTrimmedLength(int length, bool valid)
    {
        var command = ValidRequest() with
        {
            Profile = new("valid@example.com", " " + new string('x', length) + " "),
        };
        new CreateUserAccountCommandValidator().Validate(command).IsValid.ShouldBe(valid);
    }

    [TestCase(500, true)]
    [TestCase(501, false)]
    public void ReasonShouldEnforceTrimmedLength(int length, bool valid)
    {
        var command = ValidRequest() with { Reason = " " + new string('x', length) + " " };
        new CreateUserAccountCommandValidator().Validate(command).IsValid.ShouldBe(valid);
    }

    [TestCase("not-an-email")]
    [TestCase("a\n@local")]
    [TestCase(null)]
    public void LoginShouldRejectInvalidValues(string? login)
    {
        var command = ValidRequest() with { Profile = new(login!, "Name") };
        new CreateUserAccountCommandValidator()
            .Validate(command)
            .Errors.ShouldContain(error => error.PropertyName == "profile.loginIdentifier");
    }

    [Test]
    public void MissingNestedObjectsShouldCollectIndependentErrorsWithoutDereferencingNull()
    {
        var command = ValidRequest() with
        {
            Profile = null!,
            Credentials = null!,
            Access = null!,
            Reason = "",
        };
        var result = new CreateUserAccountCommandValidator().Validate(command);
        result
            .Errors.Select(error => error.PropertyName)
            .ShouldBe(["profile", "credentials", "access", "reason"], ignoreOrder: true);
    }

    [Test]
    public void MissingAssignmentsAndMalformedEntriesShouldBeFieldErrors()
    {
        var accessValues = new InitialUserAccess[]
        {
            new(false, null!),
            new(false, [null!]),
            new(false, [new(Guid.NewGuid(), Guid.NewGuid(), null!)]),
            new(false, [new(Guid.NewGuid(), Guid.NewGuid(), [null!])]),
        };
        foreach (var access in accessValues)
        {
            var result = new CreateUserAccountCommandValidator().Validate(
                ValidRequest() with
                {
                    Access = access,
                }
            );
            result.Errors.ShouldContain(error => error.PropertyName == "access.assignments");
        }
    }

    [Test]
    public void PasswordValidatorsShouldOnlyRequirePresenceAndNeverApplyIdentityStrengthRules()
    {
        var validator = new ChangeOwnPasswordCommandValidator();
        var request = new ChangeOwnPasswordCommand(Guid.NewGuid(), " current ", " ");
        validator.Validate(request).IsValid.ShouldBeTrue();
        request.CurrentPassword.ShouldBe(" current ");
        request.NewPassword.ShouldBe(" ");
        validator
            .Validate(request with { CurrentPassword = null!, NewPassword = "" })
            .Errors.Select(error => error.PropertyName)
            .ShouldBe(["currentPassword", "newPassword"], ignoreOrder: true);
        validator
            .Validate(request with { CurrentPassword = null!, NewPassword = "" })
            .Errors.Select(error => error.ErrorMessage)
            .ShouldBe(["A password is required.", "A password is required."]);
        new CreateUserAccountCommandValidator()
            .Validate(ValidRequest() with { Credentials = new("") })
            .Errors.ShouldContain(error => error.PropertyName == "credentials.initialPassword");
        new ResetUserPasswordCommandValidator()
            .Validate(new ResetUserPasswordCommand(Guid.NewGuid(), Guid.NewGuid(), "", ""))
            .Errors.Select(error => error.PropertyName)
            .ShouldBe(["newPassword", "reason"], ignoreOrder: true);
    }
}
