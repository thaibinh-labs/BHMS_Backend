using BHMS_Backend.Application.Access.Auditing;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Auditing;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Auditing;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Auditing;
using BHMS_Backend.Application.Users.Auditing;
using Moq;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Audit;

public sealed class AuditWriteTests
{
    private readonly Mock<IAuditEventWriter> _writer = new();

    private Validating Service() =>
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
            _writer.Object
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
            "metadata" => draft with { RequiredCapability = "unknown.capability" },
            "duplicate" => draft with
            {
                Changes = [new("Name", null, "one"), new("Name", null, "two")],
            },
            "field" => draft with { Changes = [new("Secret", null, "credential-content")] },
            "marker" => draft with { Changes = [new("Address", "set", "sensitive-address")] },
            "fixed" => Succeeded(
                new PropertyAuditDefinitions().Definition(AuditAction.CreateProperty),
                draft.Actor,
                draft.ResourceId!.Value,
                draft.PropertyId,
                [PropertyAuditDefinitions.Code.Change(null, "P-1")]
            ),
            "property" => draft with { PropertyId = null },
            "null-after" => draft with { Changes = [new("Name", "before", null)] },
            "global-property" => new AuditEventDraft(
                AuditActorSnapshot.System,
                AuditAction.BootstrapOwner,
                null,
                AuditResourceType.User,
                draft.ResourceId,
                draft.PropertyId,
                null,
                UserAuditEvents.Bootstrapped("Owner")
            ),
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
        var denial = Denied(
            new PropertyAuditDefinitions().Definition(AuditAction.UpdateProperty),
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
        var lifecycle = Succeeded(
            new PropertyAuditDefinitions().Definition(AuditAction.DeactivateProperty),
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
                Succeeded(
                    new UserAuditDefinitions().Definition(AuditAction.ResetUserPassword),
                    draft.Actor,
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
        var roles = new List<AuditActorRole> { new("Role") };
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
        const string role = "Manager";
        UserAuditEvents
            .Created(false, [new(property, role)])
            .Single(value => value.Name == "Assignments")
            .After.ShouldBe($"{property:D}:{role}:");
        UserAuditEvents.ProfileChanged().Single().After.ShouldBe("Changed");
        UserAuditEvents.StatusChanged(true, false).Single().After.ShouldBe("False");
        FloorAuditEvents.Updated(new("same", null), new("same", 12)).Single().After.ShouldBe("12");
    }

    [Test]
    public void NullableBusinessFieldsShouldAllowClearingAfterValues()
    {
        var draft = Draft();
        Service()
            .StageSucceeded(
                Succeeded(
                    new FloorAuditDefinitions().Definition(AuditAction.UpdateFloor),
                    draft.Actor,
                    draft.ResourceId!.Value,
                    draft.PropertyId,
                    FloorAuditEvents.Updated(new("same", 12), new("same", null))
                )
            );
        _writer.Verify(
            writer => writer.StageSucceeded(It.IsAny<ValidatedAuditEvent>()),
            Times.Once
        );
    }

    private static AuditEventDraft Draft() =>
        Succeeded(
            new PropertyAuditDefinitions().Definition(AuditAction.UpdateProperty),
            new("User", Guid.NewGuid(), [], [Capabilities.PropertyRead]),
            Guid.NewGuid(),
            Guid.NewGuid(),
            PropertyAuditEvents.Updated(new("before", null, null), new("after", null, null))
        );

    private static AuditEventDraft Succeeded(
        AuditOperationDefinition operation,
        AuditActorSnapshot actor,
        Guid resourceId,
        Guid? propertyId,
        IReadOnlyCollection<AuditFieldChange> changes,
        string? businessReason = null,
        string? resourceReference = null
    ) =>
        new(
            actor,
            operation.Action,
            Capabilities.PropertyManage,
            operation.ResourceType,
            resourceId,
            propertyId,
            null,
            changes,
            BusinessReason: businessReason,
            ResourceReference: resourceReference
        );

    private static AuditEventDraft Denied(
        AuditOperationDefinition operation,
        AuditActorSnapshot actor,
        Guid? resourceId,
        Guid? propertyId,
        string reasonCode
    ) =>
        new(
            actor,
            operation.Action,
            Capabilities.PropertyManage,
            operation.ResourceType,
            resourceId,
            propertyId,
            null,
            [],
            reasonCode
        );

    // Validates the way AuditRecorder does before it hands an event to the writer.
    private sealed class Validating(AuditCatalog catalog, IAuditEventWriter writer)
    {
        public void StageSucceeded(AuditEventDraft draft) =>
            writer.StageSucceeded(
                ValidatedAuditEvent.Prepare(draft, AuditOutcome.Succeeded, catalog)
            );

        public Task WriteDeniedAsync(AuditEventDraft draft) =>
            writer.WriteDeniedAsync(
                ValidatedAuditEvent.Prepare(draft, AuditOutcome.Denied, catalog)
            );
    }
}
