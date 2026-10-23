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
    [TestCase("ConcurrencyFailure", ApplicationErrorKind.Concurrency, null)]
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
        result.Error.CurrentVersion.ShouldBeNull();
        result.Error.SafeMessage?.ShouldNotContain("sensitive provider detail");
        result
            .Error.FieldErrors.Values.SelectMany(values => values)
            .ShouldNotContain("sensitive provider detail");
    }

    [TestCase("DuplicateRoleName", "ConcurrencyFailure", ApplicationErrorKind.Duplicate)]
    [TestCase("ConcurrencyFailure", "ProtectedOwnerInvariant", ApplicationErrorKind.Concurrency)]
    [TestCase("ProtectedOwnerInvariant", "UnknownFailure", ApplicationErrorKind.Lifecycle)]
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
            var error = RoleOutcomeTranslator.Translate(IdentityResult.Failed(ordered)).Error;
            error.Kind.ShouldBe(expectedKind);
            error.FieldErrors.ShouldBeEmpty();
            error.SafeMessage.ShouldBe(
                expectedKind switch
                {
                    ApplicationErrorKind.Duplicate =>
                        "A role with the same name already exists in this Property.",
                    ApplicationErrorKind.Concurrency =>
                        "The resource changed concurrently. Reload and retry.",
                    _ =>
                        "The protected Owner must remain active and retain critical administration capabilities.",
                }
            );
            error.DenialReasonCode.ShouldBe(
                expectedKind switch
                {
                    ApplicationErrorKind.Duplicate => AuditReasonCode.DuplicateRole,
                    ApplicationErrorKind.Concurrency => null,
                    _ => AuditReasonCode.ProtectedOwner,
                }
            );
        }
    }

    [Test]
    public void SuccessShouldRemainCompletion() =>
        RoleOutcomeTranslator.Translate(IdentityResult.Success).IsSuccess.ShouldBeTrue();
}
