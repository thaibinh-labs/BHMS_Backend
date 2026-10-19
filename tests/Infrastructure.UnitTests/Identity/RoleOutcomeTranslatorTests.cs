using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Infrastructure.UnitTests.Identity;

public sealed class RoleOutcomeTranslatorTests
{
    [TestCase("DuplicateRoleName", ApplicationErrorKind.Duplicate, AuditReasonCode.DuplicateRole)]
    [TestCase(
        "ConcurrencyFailure",
        ApplicationErrorKind.Concurrency,
        AuditReasonCode.AccessConcurrencyConflict
    )]
    [TestCase(
        "ProtectedOwnerInvariant",
        ApplicationErrorKind.Lifecycle,
        AuditReasonCode.ProtectedOwner
    )]
    [TestCase("InvalidRoleName", ApplicationErrorKind.Validation, null)]
    [TestCase("UnknownFailure", ApplicationErrorKind.Validation, null)]
    public void ProviderCodesShouldControlClassificationAndSafeAuditMetadata(
        string code,
        ApplicationErrorKind kind,
        string? reason
    )
    {
        var result = RoleOutcomeTranslator.Translate(
            IdentityResult.Failed(
                new IdentityError { Code = code, Description = "sensitive provider detail" }
            )
        );
        result.Error.Kind.ShouldBe(kind);
        result.Error.DenialReasonCode.ShouldBe(reason);
        result.Error.SafeMessage?.ShouldNotContain("sensitive provider detail");
        result
            .Error.FieldErrors.Values.SelectMany(values => values)
            .ShouldNotContain("sensitive provider detail");
    }

    [Test]
    public void SuccessShouldRemainCompletion() =>
        RoleOutcomeTranslator.Translate(IdentityResult.Success).IsSuccess.ShouldBeTrue();
}
