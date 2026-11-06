using System.Globalization;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Infrastructure.UnitTests.Identity;

public sealed class LocalizedIdentityErrorDescriberTests
{
    internal static IdentityErrorDescriber CreateDescriber() =>
        (IdentityErrorDescriber)
            Activator.CreateInstance(
                typeof(IdentityService).Assembly.GetType(
                    "BHMS_Backend.Infrastructure.Identity.LocalizedIdentityErrorDescriber",
                    throwOnError: true
                )!,
                nonPublic: true
            )!;

    [TestCase("en")]
    [TestCase("vi")]
    [TestCase("vi-VN")]
    public void EverySupportedPasswordCodeShouldRetainItsCodeAndResolveAtCallTime(string language)
    {
        var describer = CreateDescriber();
        var previousUi = CultureInfo.CurrentUICulture;
        var previousData = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
            IdentityError[] errors =
            [
                describer.PasswordMismatch(),
                describer.PasswordTooShort(12),
                describer.PasswordRequiresNonAlphanumeric(),
                describer.PasswordRequiresDigit(),
                describer.PasswordRequiresLower(),
                describer.PasswordRequiresUpper(),
                describer.PasswordRequiresUniqueChars(4),
            ];
            errors
                .Select(error => error.Code)
                .ShouldBe([
                    "PasswordMismatch",
                    "PasswordTooShort",
                    "PasswordRequiresNonAlphanumeric",
                    "PasswordRequiresDigit",
                    "PasswordRequiresLower",
                    "PasswordRequiresUpper",
                    "PasswordRequiresUniqueChars",
                ]);
            errors.ShouldAllBe(error => !string.IsNullOrWhiteSpace(error.Description));
            errors[0]
                .Description.ShouldBe(
                    language == "en" ? "Incorrect password." : "Mật khẩu hiện tại không chính xác."
                );
            errors[1]
                .Description.ShouldBe(
                    language == "en"
                        ? "Passwords must be at least 12 characters."
                        : "Mật khẩu phải có ít nhất 12 ký tự."
                );
            errors[6]
                .Description.ShouldBe(
                    language == "en"
                        ? "Passwords must use at least 4 different characters."
                        : "Mật khẩu phải sử dụng ít nhất 4 ký tự khác nhau."
                );
            if (language == "en")
            {
                var original = new IdentityErrorDescriber();
                errors
                    .Select(error => error.Description)
                    .ShouldBe(
                        new[]
                        {
                            original.PasswordMismatch(),
                            original.PasswordTooShort(12),
                            original.PasswordRequiresNonAlphanumeric(),
                            original.PasswordRequiresDigit(),
                            original.PasswordRequiresLower(),
                            original.PasswordRequiresUpper(),
                            original.PasswordRequiresUniqueChars(4),
                        }.Select(error => error.Description)
                    );
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = previousUi;
            CultureInfo.CurrentCulture = previousData;
        }
    }

    [TestCase("en", "The supplied value is invalid.")]
    [TestCase("vi", "Giá trị đã cung cấp không hợp lệ.")]
    public void UnknownPasswordDescriptionsShouldStayPrivateWithoutChangingClassification(
        string language,
        string expected
    )
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
            var error = IdentityOutcomeTranslator
                .Translate(
                    IdentityResult.Failed(
                        new IdentityError
                        {
                            Code = "PasswordUnknownProviderFailure",
                            Description = "private provider value",
                        }
                    ),
                    "newPassword"
                )
                .Error;
            error.FieldErrors["newPassword"].ShouldBe([expected]);
            error.DenialReasonCode.ShouldBe(AuditReasonCode.UserCredentialRejected);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
