using BHMS_Backend.Application.Access.Auditing;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Auditing;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Auditing;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Auditing;
using BHMS_Backend.Application.Users.Auditing;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Audit;

public sealed class AuditWriteTests
{
    private readonly Mock<IAuditEventWriter> _writer = new();

    private ApplicationAuditService Service() =>
        new(
            new(
                [
                    new PropertyAuditDefinitions(),
                    new BuildingAuditDefinitions(),
                    new FloorAuditDefinitions(),
                    new UserAuditDefinitions(),
                    new AccessAuditDefinitions(),
                ],
                AccessAuditDefinitions.RoleRead
            ),
            _writer.Object,
            NullLogger<ApplicationAuditService>.Instance
        );

    [TestCase("unknown")]
    [TestCase("metadata")]
    [TestCase("duplicate")]
    [TestCase("field")]
    [TestCase("marker")]
    [TestCase("fixed")]
    [TestCase("property")]
    [TestCase("null-after")]
    [TestCase("global-property")]
    public void InvalidDraftsShouldNeverReachPersistence(string invalid)
    {
        var draft = Draft();
        draft = invalid switch
        {
            "unknown" => draft with { Action = "unregistered.action" },
            "metadata" => draft with { RequiredCapability = Capabilities.AccessUsersManage },
            "duplicate" => draft with
            {
                Changes = [new("Name", null, "one"), new("Name", null, "two")],
            },
            "field" => draft with { Changes = [new("Secret", null, "credential-content")] },
            "marker" => draft with { Changes = [new("Address", "set", "sensitive-address")] },
            "fixed" => AuditEventFactory.Succeeded(
                PropertyAuditDefinitions.For(AuditAction.CreateProperty),
                draft.Actor,
                draft.ResourceId!.Value,
                draft.PropertyId,
                [PropertyAuditDefinitions.Code.Change(null, "P-1")]
            ),
            "property" => draft with { PropertyId = null },
            "null-after" => draft with { Changes = [new("Name", "before", null)] },
            "global-property" => UserAuditEvents.Bootstrap(draft.ResourceId!.Value, "Owner") with
            {
                PropertyId = draft.PropertyId,
            },
            _ => draft,
        };
        var error = Should.Throw<AuditContractViolationException>(() =>
            Service().StageSucceeded(draft)
        );
        error.Message.ShouldNotContain("credential-content");
        error.Message.ShouldNotContain("sensitive-address");
        _writer.VerifyNoOtherCalls();
    }

    [Test]
    public async Task DenialsShouldHaveOnlyReasonAndMetadata()
    {
        var draft = Draft();
        var denial = AuditEventFactory.Denied(
            PropertyAuditDefinitions.For(AuditAction.UpdateProperty),
            draft.Actor,
            draft.ResourceId,
            null,
            AuditReasonCode.MissingCapability
        );
        await Service().WriteDeniedAsync(denial);
        _writer.Verify(
            writer =>
                writer.WriteDeniedAsync(
                    It.Is<ValidatedAuditEvent>(value =>
                        value.Outcome == AuditOutcome.Denied
                        && value.Draft.Changes.Count == 0
                        && value.Draft.PropertyId == null
                    ),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _writer.Invocations.Clear();

        foreach (
            var bad in new[]
            {
                denial with
                {
                    ReasonCode = null,
                },
                denial with
                {
                    BusinessReason = "submitted reason",
                },
                denial with
                {
                    Changes = [new("Name", null, "private")],
                },
                denial with
                {
                    ResourceReference = "unapproved",
                },
            }
        )
        {
            await Should.ThrowAsync<AuditContractViolationException>(() =>
                Service().WriteDeniedAsync(bad)
            );
        }

        _writer.VerifyNoOtherCalls();
    }

    [Test]
    public void ConditionalUpdatesShouldAcceptSubsetsAndEmptyChanges()
    {
        foreach (
            var fields in new AuditFieldChange[][]
            {
                [],
                [PropertyAuditDefinitions.Name.Change("before", "after")],
                [PropertyAuditDefinitions.Address.Change(null, "private address")],
                [PropertyAuditDefinitions.Description.Change("private description", null)],
            }
        )
        {
            Service().StageSucceeded(Draft() with { Changes = fields });
        }

        _writer.Verify(
            writer => writer.StageSucceeded(It.IsAny<ValidatedAuditEvent>()),
            Times.Exactly(4)
        );
    }

    [Test]
    public void LifecycleAndAccountReasonsShouldBeValidatedBeforeWriting()
    {
        var draft = Draft();
        var lifecycle = AuditEventFactory.Succeeded(
            PropertyAuditDefinitions.For(AuditAction.DeactivateProperty),
            draft.Actor,
            draft.ResourceId!.Value,
            draft.PropertyId,
            PropertyAuditEvents.StatusChanged("active", "inactive"),
            "Reason",
            "P-1"
        );
        Service().StageSucceeded(lifecycle);
        _writer.Invocations.Clear();

        foreach (
            var invalid in new[]
            {
                lifecycle with
                {
                    BusinessReason = null,
                },
                lifecycle with
                {
                    ResourceReference = null,
                },
                lifecycle with
                {
                    ReasonCode = AuditReasonCode.MissingCapability,
                },
                UserAuditEvents.Succeeded(
                    draft.Actor,
                    UserAuditDefinitions.For(AuditAction.ResetUserPassword),
                    draft.ResourceId.Value,
                    null,
                    []
                ),
            }
        )
        {
            Should.Throw<AuditContractViolationException>(() => Service().StageSucceeded(invalid));
        }

        _writer.VerifyNoOtherCalls();
    }

    [Test]
    public void PreparedPayloadShouldOwnAnImmutableCopyAndNeverEncodeMarkersTwice()
    {
        var changes = new List<AuditFieldChange>
        {
            PropertyAuditDefinitions.Address.Change("private", null),
        };
        var capabilities = new List<string> { Capabilities.PropertyRead };
        var roles = new List<AuditActorRole> { new(Guid.NewGuid(), "Role") };
        var draft = Draft() with
        {
            Changes = changes,
            Actor = new("User", Guid.NewGuid(), roles, capabilities),
        };
        ValidatedAuditEvent? captured = null;
        _writer
            .Setup(writer => writer.StageSucceeded(It.IsAny<ValidatedAuditEvent>()))
            .Callback<ValidatedAuditEvent>(value => captured = value);
        Service().StageSucceeded(draft);
        changes.Clear();
        capabilities.Clear();
        roles.Clear();
        captured!.Draft.Changes.Single().After.ShouldBe("unset");
        captured.Draft.Actor.Capabilities.Single().ShouldBe(Capabilities.PropertyRead);
        captured.Draft.Actor.Roles.Count.ShouldBe(1);
        Should.Throw<NotSupportedException>(() =>
            ((IList<AuditFieldChange>)captured.Draft.Changes).Clear()
        );
    }

    [Test]
    public void TypedEncodersShouldPreservePersistedFormats()
    {
        var property = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var role = Guid.Parse("22222222-2222-2222-2222-222222222222");
        UserAuditEvents
            .Created(
                false,
                [new(property, role, [Capabilities.PropertyRead, Capabilities.AuditRead])]
            )
            .Single(value => value.Name == "Assignments")
            .After.ShouldBe($"{property:D}:{role:D}:audit.read,property.read");
        UserAuditEvents.ProfileChanged().Single().After.ShouldBe("Changed");
        UserAuditEvents.StatusChanged(true, false).Single().After.ShouldBe("False");
        FloorAuditEvents.Updated(new("same", null), new("same", 12)).Single().After.ShouldBe("12");
        AccessAuditEvents
            .MemberAccess(new(role, []), new(null, []))
            .Single(value => value.Name == "RoleId")
            .After.ShouldBeNull();
    }

    [Test]
    public void NullableBusinessFieldsShouldAllowClearingAfterValues()
    {
        var draft = Draft();
        Service()
            .StageSucceeded(
                AuditEventFactory.Succeeded(
                    FloorAuditDefinitions.For(AuditAction.UpdateFloor),
                    draft.Actor,
                    draft.ResourceId!.Value,
                    draft.PropertyId,
                    FloorAuditEvents.Updated(new("same", 12), new("same", null))
                )
            );
        Service()
            .StageSucceeded(
                AuditEventFactory.Succeeded(
                    AccessAuditDefinitions.For(AuditAction.ReplacePropertyAccess),
                    draft.Actor,
                    draft.ResourceId.Value,
                    draft.PropertyId,
                    AccessAuditEvents.MemberAccess(new(Guid.NewGuid(), []), new(null, []))
                )
            );
        _writer.Verify(
            writer => writer.StageSucceeded(It.IsAny<ValidatedAuditEvent>()),
            Times.Exactly(2)
        );
    }

    private static AuditEventDraft Draft() =>
        AuditEventFactory.Succeeded(
            PropertyAuditDefinitions.For(AuditAction.UpdateProperty),
            new("User", Guid.NewGuid(), [], [Capabilities.PropertyRead]),
            Guid.NewGuid(),
            Guid.NewGuid(),
            PropertyAuditEvents.Updated(new("before", null, null), new("after", null, null))
        );
}
