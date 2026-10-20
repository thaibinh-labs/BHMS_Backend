using System.Globalization;
using System.Reflection;
using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Audit;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Users;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Common.Results;

public sealed class ApplicationErrorsTests
{
    [Test]
    public void SharedCategoriesShouldHaveNeutralDefaultsAndRetainExplicitMetadata()
    {
        var id = Guid.Parse("01234567-89ab-cdef-0123-456789abcdef");
        (ApplicationError Error, ApplicationErrorKind Kind)[] neutral =
        [
            (ApplicationErrors.Unauthenticated(), ApplicationErrorKind.Unauthenticated),
            (ApplicationErrors.Forbidden(), ApplicationErrorKind.Forbidden),
            (ApplicationErrors.NotFound("Property", id), ApplicationErrorKind.NotFound),
            (ApplicationErrors.Validation("Name", "Required."), ApplicationErrorKind.Validation),
            (ApplicationErrors.Duplicate("Duplicate."), ApplicationErrorKind.Duplicate),
            (ApplicationErrors.Lifecycle("Inactive."), ApplicationErrorKind.Lifecycle),
            (ApplicationErrors.Concurrency("Reload."), ApplicationErrorKind.Concurrency),
        ];
        foreach (var (error, kind) in neutral)
        {
            error.Kind.ShouldBe(kind);
            error.DenialReasonCode.ShouldBeNull();
            error.CurrentVersion.ShouldBeNull();
        }
        ApplicationError[] explicitReasons =
        [
            ApplicationErrors.Forbidden("reason"),
            ApplicationErrors.NotFound("Property", id, "reason"),
            ApplicationErrors.Validation("Name", "Required.", "reason"),
            ApplicationErrors.Validation(
                new Dictionary<string, string[]> { ["Name"] = ["Required."] },
                "reason"
            ),
            ApplicationErrors.Duplicate("Duplicate.", "reason"),
            ApplicationErrors.Lifecycle("Inactive.", "reason"),
            ApplicationErrors.Concurrency("Reload.", "17", "reason"),
        ];
        foreach (var error in explicitReasons)
        {
            error.DenialReasonCode.ShouldBe("reason");
        }
        explicitReasons[^1].CurrentVersion.ShouldBe("17");
        explicitReasons[^1].SafeMessage.ShouldBe("Reload.");
        neutral[2]
            .Error.SafeMessage.ShouldBe($"Queried object {id:D} was not found, Key: Property");
    }

    [Test]
    public void ValidationShouldPreserveKeysMessageOrderAndCopiesWithoutDeduplicating()
    {
        string[] messages = ["Second.", "First.", "Second."];
        var fields = new Dictionary<string, string[]>
        {
            ["Name"] = messages,
            ["name"] = ["Lowercase."],
        };
        var error = ApplicationErrors.Validation(fields);
        messages[0] = "Changed.";
        fields.Clear();
        error.FieldErrors["Name"].ShouldBe(["Second.", "First.", "Second."]);
        error.FieldErrors["name"].ShouldBe(["Lowercase."]);
        ApplicationErrors
            .Validation("cursor", "Invalid.")
            .FieldErrors["cursor"]
            .ShouldBe(["Invalid."]);
        Should.Throw<ArgumentException>(() => ApplicationErrors.Validation(" ", "Invalid."));
        Should.Throw<ArgumentException>(() => ApplicationErrors.Concurrency("Reload.", " "));
    }

    [Test]
    public void SemanticFactoriesShouldPreserveAuditDefaultsAndSafeMessages()
    {
        var id = Guid.Parse("01234567-89ab-cdef-0123-456789abcdef");
        AccessErrors.Forbidden().DenialReasonCode.ShouldBe(AuditReasonCode.MissingCapability);
        AccessErrors
            .Forbidden(AuditReasonCode.SelfAssignment)
            .DenialReasonCode.ShouldBe(AuditReasonCode.SelfAssignment);
        AccessErrors.NotFound("Role", id).DenialReasonCode.ShouldBe(AuditReasonCode.TargetNotFound);
        AccessErrors
            .Concurrency("Reload.")
            .DenialReasonCode.ShouldBe(AuditReasonCode.AccessConcurrencyConflict);
        AccessErrors.Concurrency("Reload.", audit: false).DenialReasonCode.ShouldBeNull();
        var duplicate = AccessErrors.DuplicateRole();
        duplicate.Kind.ShouldBe(ApplicationErrorKind.Duplicate);
        duplicate.DenialReasonCode.ShouldBe(AuditReasonCode.DuplicateRole);
        duplicate.SafeMessage.ShouldBe(
            "A role with the same name already exists in this Property."
        );
        var cursor = AuditErrors.InvalidCursor();
        cursor.Kind.ShouldBe(ApplicationErrorKind.Validation);
        cursor.FieldErrors.Keys.ShouldBe(["cursor"]);
        cursor
            .FieldErrors["cursor"]
            .ShouldBe(["The continuation is invalid or access changed. Restart the search."]);
        cursor.DenialReasonCode.ShouldBeNull();
        var missing = UserAccountErrors.NotFound(id);
        missing.SafeMessage.ShouldBe($"Queried object {id:D} was not found, Key: User");
        missing.DenialReasonCode.ShouldBe(AuditReasonCode.TargetNotFound);
        var account = UserAccountErrors.Concurrency(id);
        account.CurrentVersion.ShouldBe(id.ToString("D"));
        account.SafeMessage.ShouldBe("The account changed. Reload and retry.");
        account.DenialReasonCode.ShouldBe(AuditReasonCode.UserConcurrencyConflict);
        UserAccountErrors.Concurrency().CurrentVersion.ShouldBeNull();
        UserAccountErrors
            .Concurrency()
            .SafeMessage.ShouldBe("The account changed concurrently. Reload and retry.");
        UserAccountErrors
            .DuplicateLogin()
            .DenialReasonCode.ShouldBe(AuditReasonCode.UserDuplicateLogin);
        UserAccountErrors
            .DuplicateLogin()
            .SafeMessage.ShouldBe("The login identifier is already in use.");
    }

    [TestCase(null, null)]
    [TestCase(0u, "0")]
    [TestCase(uint.MaxValue, "4294967295")]
    public void PropertyVersionFormattingShouldRemainInvariant(uint? version, string? expected)
    {
        // The factory is intentionally internal; inspect it without widening production visibility.
        var factory = typeof(ApplicationError).Assembly.GetType(
            "BHMS_Backend.Application.Properties.PropertyErrors",
            throwOnError: true
        )!;
        var method = factory.GetMethod(
            "Concurrency",
            BindingFlags.Static | BindingFlags.NonPublic
        )!;
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar-SA");
            var error = (ApplicationError)method.Invoke(null, ["Reload.", version])!;
            error.Kind.ShouldBe(ApplicationErrorKind.Concurrency);
            error.SafeMessage.ShouldBe("Reload.");
            error.CurrentVersion.ShouldBe(expected);
            error.DenialReasonCode.ShouldBeNull();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
