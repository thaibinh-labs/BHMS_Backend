using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Infrastructure.UnitTests.Identity;

public sealed class IdentityOutcomeTranslatorTests
{
    [TestCase(
        "DuplicateUserName",
        ApplicationErrorKind.Duplicate,
        AuditReasonCode.UserDuplicateLogin
    )]
    [TestCase("DuplicateEmail", ApplicationErrorKind.Duplicate, AuditReasonCode.UserDuplicateLogin)]
    [TestCase("ConcurrencyFailure", ApplicationErrorKind.Concurrency, null)]
    public void KnownCodesShouldCarryExplicitFailureAndAuditClassification(
        string code,
        ApplicationErrorKind kind,
        string? reason
    )
    {
        var result = IdentityOutcomeTranslator.Translate(
            IdentityResult.Failed(
                new IdentityError { Code = code, Description = "sensitive provider detail" }
            ),
            "newPassword"
        );
        result.Error.Kind.ShouldBe(kind);
        result.Error.DenialReasonCode.ShouldBe(reason);
        result.Error.CurrentVersion.ShouldBeNull();
        result.Error.SafeMessage.ShouldNotBeNull();
        result.Error.SafeMessage.ShouldNotContain("sensitive provider detail");
    }

    [TestCase("profile")]
    [TestCase("newPassword")]
    [TestCase("credentials.initialPassword")]
    public void UnknownIdentityErrorsShouldBeSafeAndNeverInferCredentialReasonFromField(
        string field
    )
    {
        var result = IdentityOutcomeTranslator.Translate(
            IdentityResult.Failed(
                new IdentityError
                {
                    Code = "CustomRejection",
                    Description = "sensitive provider detail",
                }
            ),
            field
        );
        result.Error.Kind.ShouldBe(ApplicationErrorKind.Validation);
        result.Error.DenialReasonCode.ShouldBe(AuditReasonCode.UserIdentityRejected);
        result.Error.FieldErrors[field].ShouldBe(["The supplied value is invalid."]);
    }

    [Test]
    public void PasswordCodesShouldPreserveKeysMessagesAndCredentialReasonIndependentlyOfField()
    {
        var result = IdentityOutcomeTranslator.Translate(
            IdentityResult.Failed(
                new IdentityError
                {
                    Code = "PasswordMismatch",
                    Description = "Incorrect password.",
                },
                new IdentityError
                {
                    Code = "PasswordTooShort",
                    Description = "Password is too short.",
                }
            ),
            "profile"
        );
        result.Error.Kind.ShouldBe(ApplicationErrorKind.Validation);
        result.Error.DenialReasonCode.ShouldBe(AuditReasonCode.UserCredentialRejected);
        result.Error.FieldErrors["currentPassword"].ShouldBe(["Incorrect password."]);
        result.Error.FieldErrors["profile"].ShouldBe(["Password is too short."]);
    }

    [TestCase("DuplicateEmail", "ConcurrencyFailure", ApplicationErrorKind.Duplicate)]
    [TestCase("DuplicateUserName", "PasswordTooShort", ApplicationErrorKind.Duplicate)]
    [TestCase("ConcurrencyFailure", "PasswordMismatch", ApplicationErrorKind.Concurrency)]
    public void MixedProviderCodesShouldRetainPrecedenceRegardlessOfInputOrder(
        string first,
        string second,
        ApplicationErrorKind expectedKind
    )
    {
        var errors = new[]
        {
            new IdentityError { Code = first, Description = "provider detail" },
            new IdentityError { Code = second, Description = "provider detail" },
        };
        foreach (var ordered in new[] { errors, errors.Reverse().ToArray() })
        {
            var error = IdentityOutcomeTranslator
                .Translate(IdentityResult.Failed(ordered), "newPassword")
                .Error;
            error.Kind.ShouldBe(expectedKind);
            error.FieldErrors.ShouldBeEmpty();
            error.SafeMessage.ShouldBe(
                expectedKind == ApplicationErrorKind.Duplicate
                    ? "The login identifier is already in use."
                    : "The resource changed concurrently. Reload and retry."
            );
            error.DenialReasonCode.ShouldBe(
                expectedKind == ApplicationErrorKind.Duplicate
                    ? AuditReasonCode.UserDuplicateLogin
                    : null
            );
        }
    }

    [Test]
    public void SuccessfulIdentityResultShouldProduceCompletion() =>
        IdentityOutcomeTranslator
            .Translate(IdentityResult.Success, "profile")
            .IsSuccess.ShouldBeTrue();
}
