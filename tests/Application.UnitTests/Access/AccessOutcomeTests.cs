using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Access;

public sealed class AccessOutcomeTests
{
    [TestCase(1, false)]
    [TestCase(2, true)]
    public void LastOwnerGuardShouldReturnAnExplicitLifecycleReason(int count, bool expectedSuccess)
    {
        var result = AccessPolicy.PreserveLastOwner(true, true, false, count);
        result.IsSuccess.ShouldBe(expectedSuccess);
        if (result.IsFailure)
        {
            result.Error.Kind.ShouldBe(ApplicationErrorKind.Lifecycle);
            result.Error.DenialReasonCode.ShouldBe(AuditReasonCode.LastActiveOwner);
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ProtectedRoleGuardShouldRejectDisabledOrMissingCriticalCapabilities(bool enabled)
    {
        var result = AccessPolicy.PreserveProtectedRole(
            enabled,
            enabled ? [] : CapabilityCatalog.CriticalOwnerKeys.ToArray()
        );
        result.Error.Kind.ShouldBe(ApplicationErrorKind.Lifecycle);
        result.Error.DenialReasonCode.ShouldBe(AuditReasonCode.ProtectedOwner);
    }

    [Test]
    public void UnknownAndOwnerOnlyKeysShouldRemainSemanticChecksAfterShapeValidation()
    {
        AccessInputRules
            .Capabilities(["unknown.capability", Capabilities.PropertyCreate])
            .IsSuccess.ShouldBeTrue();
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    public void MalformedCapabilityCollectionsShouldHaveNoDenialMetadata(int scenario)
    {
        string[]? values = scenario switch
        {
            0 => null,
            1 => [null!],
            _ => ["property.read", "property.read"],
        };
        var result = AccessInputRules.Capabilities(values);
        result.Error.Kind.ShouldBe(ApplicationErrorKind.Validation);
        result.Error.DenialReasonCode.ShouldBeNull();
        result.Error.FieldErrors.Keys.ShouldBe(["capabilities"]);
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void MalformedAssignmentsShouldHaveNoDenialMetadata(int scenario)
    {
        var id = Guid.NewGuid();
        PropertyAccessAssignment[]? assignments = scenario switch
        {
            0 => null,
            1 => [null!],
            2 => [new(id, Guid.NewGuid(), null!)],
            _ => [new(id, Guid.NewGuid(), []), new(id, Guid.NewGuid(), [])],
        };
        var result = AccessInputRules.Assignments(assignments);
        result.Error.Kind.ShouldBe(ApplicationErrorKind.Validation);
        result.Error.DenialReasonCode.ShouldBeNull();
    }
}
