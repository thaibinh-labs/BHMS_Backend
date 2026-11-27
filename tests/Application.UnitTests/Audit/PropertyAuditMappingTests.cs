using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Properties.Auditing;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Auditing;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Auditing;
using BHMS_Backend.Domain.Properties;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Audit;

/// <summary>The Property, Building and Floor maps produce the payloads stored before the maps.</summary>
public sealed class PropertyAuditMappingTests
{
    private static readonly AuditCatalog s_catalog = new(
        [
            new PropertyAuditDefinitions(),
            new BuildingAuditDefinitions(),
            new FloorAuditDefinitions(),
        ],
        AuditVisibilityRequirement.Owner
    );

    private AuditScope _scope = null!;

    [SetUp]
    public void SetUp() => _scope = new(s_catalog);

    [Test]
    public void PropertyUpdatesShouldRecordNamesAndOnlyThePresenceOfPrivateText()
    {
        var property = Loaded(Property.Create("AUDIT-P", "Original", "Old address", "Old text"));
        property.UpdateDetails("Updated", "New address", "New text");
        Verify(
            AuditAction.UpdateProperty,
            AuditResourceType.Property,
            property.Id,
            [
                new("Name", "Original", "Updated"),
                new("Address", "set", "set"),
                new("Description", "set", "set"),
            ]
        );
        _scope.Rebase();

        property.UpdateDetails("Updated", null, "New text");
        Verify(
            AuditAction.UpdateProperty,
            AuditResourceType.Property,
            property.Id,
            [new("Address", "set", "unset")]
        );
        _scope.Rebase();

        property.UpdateDetails("Updated", null, "New text");
        Verify(AuditAction.UpdateProperty, AuditResourceType.Property, property.Id, []);
    }

    [Test]
    public void FloorUpdatesShouldPreserveDirectionAndNullableClearing()
    {
        var floor = Loaded(Floor.Create(Guid.NewGuid(), Guid.NewGuid(), "F-1", "Before", 12));
        floor.UpdateDetails("After", null);
        Verify(
            AuditAction.UpdateFloor,
            AuditResourceType.Floor,
            floor.Id,
            [new("Name", "Before", "After"), new("DisplayOrder", "12", null)]
        );
    }

    [Test]
    public void CreationShouldRecordCodeAndStatusForEveryResource()
    {
        AuditFieldChange[] created = [new("Code", null, "R-1"), new("Status", null, "active")];
        var property = Added(Property.Create("R-1", "Name"));
        var building = Added(Building.Create(property.Id, "R-1", "Name"));
        var floor = Added(Floor.Create(property.Id, building.Id, "R-1", "Name"));

        Verify(AuditAction.CreateProperty, AuditResourceType.Property, property.Id, created);
        Verify(AuditAction.CreateBuilding, AuditResourceType.Building, building.Id, created);
        Verify(AuditAction.CreateFloor, AuditResourceType.Floor, floor.Id, created);
    }

    [Test]
    public void StatusChangesShouldRecordTheTransitionAndTheCodeAsReference()
    {
        var building = Loaded(Building.Create(Guid.NewGuid(), "B-1", "Name"));
        building.Deactivate();
        var deactivate = s_catalog.Find(
            AuditAction.DeactivateBuilding,
            AuditResourceType.Building
        )!;

        _scope.Captured(deactivate, building.Id).ShouldBe([new("Status", "active", "inactive")]);
        _scope.ReferenceOf(deactivate, building.Id).ShouldBe("B-1");
        var update = s_catalog.Find(AuditAction.UpdateBuilding, AuditResourceType.Building)!;
        _scope.ReferenceOf(update, building.Id).ShouldBeNull();
    }

    private T Loaded<T>(T entity)
        where T : class
    {
        _scope.Track(entity, added: false);
        return entity;
    }

    private T Added<T>(T entity)
        where T : class
    {
        _scope.Track(entity, added: true);
        return entity;
    }

    private void Verify(string action, string resourceType, Guid id, AuditFieldChange[] expected)
    {
        var operation = s_catalog.Find(action, resourceType)!;
        var changes = _scope.Captured(operation, id).ToArray();
        changes.ShouldBe(expected);
        ValidatedAuditEvent
            .Prepare(
                new AuditEventDraft(
                    AuditActorSnapshot.System,
                    operation.Action,
                    null,
                    operation.ResourceType,
                    id,
                    Guid.NewGuid(),
                    null,
                    changes
                ),
                AuditOutcome.Succeeded,
                s_catalog
            )
            .Draft.Changes.ShouldBe(expected);
    }
}
