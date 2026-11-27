using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Auditing;

public sealed class BuildingAuditDefinitions : IAuditDefinitionProvider
{
    private static readonly AuditReason s_reason = AuditReason.Required(
        AuditVisibilityRequirement.OwnerOrAnyCapability(Capabilities.PropertyManage)
    );

    public static AuditField<string?> Code { get; } =
        AuditField.Text("Code", AuditVisibilityRequirement.AuditReader);

    public static AuditField<string?> Status { get; } =
        AuditField.Canonical<PropertyStatus>(
            "Status",
            AuditVisibilityRequirement.AuditReader,
            PropertyStatusExtensions.TryFromCanonicalValue
        );

    public static AuditField<string?> Name { get; } =
        AuditField.Text(
            "Name",
            AuditVisibilityRequirement.OwnerOrAnyCapability(Capabilities.PropertyRead)
        );

    private static readonly AuditEntity<Building> s_entity = AuditEntity
        .For<Building>(AuditResourceType.Building, building => building.Id)
        .Reference(building => building.Code?.Value)
        .Field(Code, building => building.Code?.Value)
        .Field(Status, building => building.Status.ToCanonicalValue())
        .Field(Name, building => building.Name);

    public IEnumerable<AuditEntity> Entities { get; } = [s_entity];

    public IEnumerable<AuditOperationDefinition> Definitions { get; } =
    [
        new(AuditAction.CreateBuilding, AuditResourceType.Building, [Code, Status]),
        new(AuditAction.UpdateBuilding, AuditResourceType.Building, [Name], variableFields: true),
        new(
            AuditAction.DeactivateBuilding,
            AuditResourceType.Building,
            [Status],
            reason: s_reason,
            reference: true
        ),
        new(
            AuditAction.ReactivateBuilding,
            AuditResourceType.Building,
            [Status],
            reason: s_reason,
            reference: true
        ),
    ];
}
