using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Properties.Auditing;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Auditing;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Auditing;
using BHMS_Backend.Domain.Properties;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Audit;

public sealed class PropertyAuditMappingTests
{
    [Test]
    public void PropertySnapshotsShouldRetainBeforeValuesAcrossDomainMutation()
    {
        var property = Property.Create(
            "AUDIT-P",
            "Original",
            "Old private address",
            "Old private description"
        );
        var before = new PropertyDetailsAuditSnapshot(
            property.Name,
            property.Address,
            property.Description
        );
        property.UpdateDetails("Updated", "New private address", "New private description");
        var after = new PropertyDetailsAuditSnapshot(
            property.Name,
            property.Address,
            property.Description
        );

        before.ShouldBe(
            new PropertyDetailsAuditSnapshot(
                "Original",
                "Old private address",
                "Old private description"
            )
        );
        Verify(
            AuditAction.UpdateProperty,
            PropertyAuditEvents.Updated(before, after),
            [
                new("Name", "Original", "Updated"),
                new("Address", "set", "set"),
                new("Description", "set", "set"),
            ]
        );
    }

    [Test]
    public void PropertyChangesShouldDistinguishClearingSettingAndUnchangedValues()
    {
        Verify(
            AuditAction.UpdateProperty,
            PropertyAuditEvents.Updated(new("Same", "Private", null), new("Same", null, "Private")),
            [new("Address", "set", "unset"), new("Description", "unset", "set")]
        );
        Verify(
            AuditAction.UpdateProperty,
            PropertyAuditEvents.Updated(new("Same", "Private", null), new("Same", "Private", null)),
            []
        );
        Verify(
            AuditAction.UpdateProperty,
            PropertyAuditEvents.Updated(new("name", null, null), new("Name", null, null)),
            [new("Name", "name", "Name")]
        );
    }

    [Test]
    public void FloorChangesShouldPreserveDirectionNullableClearingAndUnchangedFields()
    {
        Verify(
            AuditAction.UpdateFloor,
            FloorAuditEvents.Updated(new("Before", 12), new("After", null)),
            [new("Name", "Before", "After"), new("DisplayOrder", "12", null)]
        );
        Verify(
            AuditAction.UpdateFloor,
            FloorAuditEvents.Updated(new("Same", null), new("Same", 12)),
            [new("DisplayOrder", null, "12")]
        );
        Verify(
            AuditAction.UpdateFloor,
            FloorAuditEvents.Updated(new("Same", 12), new("Same", 12)),
            []
        );
    }

    [Test]
    public void BuildingUpdatesShouldEmitOnlyChangedNames()
    {
        Verify(
            AuditAction.UpdateBuilding,
            BuildingAuditEvents.Updated("Before", "After"),
            [new("Name", "Before", "After")]
        );
        Verify(AuditAction.UpdateBuilding, BuildingAuditEvents.Updated("Same", "Same"), []);
    }

    [Test]
    public void CreationAndStatusFactoriesShouldPreserveExactPayloadsForEveryResource()
    {
        AuditFieldChange[] created = [new("Code", null, "R-1"), new("Status", null, "active")];
        AuditFieldChange[] deactivated = [new("Status", "active", "inactive")];
        AuditFieldChange[] reactivated = [new("Status", "inactive", "active")];
        Verify(AuditAction.CreateProperty, PropertyAuditEvents.Created("R-1", "active"), created);
        Verify(AuditAction.CreateBuilding, BuildingAuditEvents.Created("R-1", "active"), created);
        Verify(AuditAction.CreateFloor, FloorAuditEvents.Created("R-1", "active"), created);
        Verify(
            AuditAction.DeactivateProperty,
            PropertyAuditEvents.StatusChanged("active", "inactive"),
            deactivated
        );
        Verify(
            AuditAction.DeactivateBuilding,
            BuildingAuditEvents.StatusChanged("active", "inactive"),
            deactivated
        );
        Verify(
            AuditAction.DeactivateFloor,
            FloorAuditEvents.StatusChanged("active", "inactive"),
            deactivated
        );
        Verify(
            AuditAction.ReactivateProperty,
            PropertyAuditEvents.StatusChanged("inactive", "active"),
            reactivated
        );
        Verify(
            AuditAction.ReactivateBuilding,
            BuildingAuditEvents.StatusChanged("inactive", "active"),
            reactivated
        );
        Verify(
            AuditAction.ReactivateFloor,
            FloorAuditEvents.StatusChanged("inactive", "active"),
            reactivated
        );
    }

    private static void Verify(
        string action,
        IReadOnlyCollection<AuditFieldChange> changes,
        AuditFieldChange[] expected
    )
    {
        changes.ShouldBe(expected);
        var writer = new Mock<IAuditEventWriter>();
        var service = new ApplicationAuditService(
            new AuditContractCatalog(
                [
                    new PropertyAuditDefinitions(),
                    new BuildingAuditDefinitions(),
                    new FloorAuditDefinitions(),
                ],
                AuditVisibilityRequirement.Owner
            ),
            writer.Object,
            NullLogger<ApplicationAuditService>.Instance
        );
        var operation = action switch
        {
            AuditAction.CreateBuilding
            or AuditAction.UpdateBuilding
            or AuditAction.DeactivateBuilding
            or AuditAction.ReactivateBuilding => BuildingAuditDefinitions.For(action),
            AuditAction.CreateFloor
            or AuditAction.UpdateFloor
            or AuditAction.DeactivateFloor
            or AuditAction.ReactivateFloor => FloorAuditDefinitions.For(action),
            _ => PropertyAuditDefinitions.For(action),
        };
        service.StageSucceeded(
            AuditEventFactory.Succeeded(
                operation,
                AuditActorSnapshot.System,
                Guid.NewGuid(),
                Guid.NewGuid(),
                changes,
                businessReason: operation.RequiresReason ? "Reason" : null,
                resourceReference: operation.RequiresReference ? "R-1" : null
            )
        );
        writer.Verify(
            value =>
                value.StageSucceeded(
                    It.Is<ValidatedAuditEvent>(audit =>
                        audit.Draft.Action == action && audit.Draft.Changes.SequenceEqual(expected)
                    )
                ),
            Times.Once
        );
    }
}
