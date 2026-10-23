using System.Globalization;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Infrastructure.UnitTests.Identity;

public sealed class IdentityMessagePresentationTests
{
    [TestCase("en")]
    [TestCase("vi-VN")]
    public void MixedPasswordAndUnknownErrorsShouldRetainGroupingDuplicatesAndSafeMessages(
        string culture
    )
    {
        WithCulture(
            culture,
            () =>
            {
                var error = IdentityOutcomeTranslator
                    .Translate(
                        IdentityResult.Failed(
                            new IdentityError
                            {
                                Code = "PasswordMismatch",
                                Description = "Incorrect password.",
                            },
                            new IdentityError
                            {
                                Code = "UnknownFailure",
                                Description = "private provider text",
                            },
                            new IdentityError
                            {
                                Code = "UnknownFailure",
                                Description = "other private text",
                            }
                        ),
                        "credentials.initialPassword"
                    )
                    .Error;

                error.Kind.ShouldBe(ApplicationErrorKind.Validation);
                error.FieldErrors.Keys.ShouldBe(
                    ["currentPassword", "credentials.initialPassword"],
                    ignoreOrder: true
                );
                error.FieldErrors["currentPassword"].ShouldBe(["Incorrect password."]);
                error
                    .FieldErrors["credentials.initialPassword"]
                    .ShouldBe(["The supplied value is invalid.", "The supplied value is invalid."]);
                error.DenialReasonCode.ShouldBe(AuditReasonCode.UserCredentialRejected);
                error.SafeMessage.ShouldBeNull();
                error.CurrentVersion.ShouldBeNull();
            }
        );
    }

    [TestCase("en")]
    [TestCase("vi-VN")]
    public void UnknownRoleErrorsShouldRetainTheSafeNameFieldWithoutAuditMetadata(string culture)
    {
        WithCulture(
            culture,
            () =>
            {
                foreach (var code in new[] { "InvalidRoleName", "UnknownFailure" })
                {
                    var error = RoleOutcomeTranslator
                        .Translate(
                            IdentityResult.Failed(
                                new IdentityError
                                {
                                    Code = code,
                                    Description = "private provider text",
                                }
                            )
                        )
                        .Error;
                    error.Kind.ShouldBe(ApplicationErrorKind.Validation);
                    error.FieldErrors.Keys.ShouldBe(["name"]);
                    error.FieldErrors["name"].ShouldBe(["The role name is invalid."]);
                    error.DenialReasonCode.ShouldBeNull();
                    error.CurrentVersion.ShouldBeNull();
                }
            }
        );
    }

    private static void WithCulture(string culture, Action assertions)
    {
        var originalCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            assertions();
        }
        finally
        {
            CultureInfo.CurrentUICulture = originalCulture;
        }
    }
}
