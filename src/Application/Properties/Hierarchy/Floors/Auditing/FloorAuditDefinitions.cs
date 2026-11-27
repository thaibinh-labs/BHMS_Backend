using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Floors.Auditing;

public sealed class FloorAuditDefinitions : IAuditDefinitionProvider
{
    private static readonly AuditVisibilityRequirement s_read =
        AuditVisibilityRequirement.OwnerOrAnyCapability(Capabilities.PropertyRead);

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

    public static AuditField<string?> Name { get; } = AuditField.Text("Name", s_read);

    public static AuditField<int?> DisplayOrder { get; } =
        AuditField.Integer("DisplayOrder", s_read, allowNullAfter: true);

    private static readonly AuditEntity<Floor> s_entity = AuditEntity
        .For<Floor>(AuditResourceType.Floor, floor => floor.Id)
        .Reference(floor => floor.Code?.Value)
        .Field(Code, floor => floor.Code?.Value)
        .Field(Status, floor => floor.Status.ToCanonicalValue())
        .Field(Name, floor => floor.Name)
        .Field(DisplayOrder, floor => floor.DisplayOrder);

    public IEnumerable<AuditEntity> Entities { get; } = [s_entity];

    public IEnumerable<AuditOperationDefinition> Definitions { get; } =
    [
        new(AuditAction.CreateFloor, AuditResourceType.Floor, [Code, Status]),
        new(
            AuditAction.UpdateFloor,
            AuditResourceType.Floor,
            [Name, DisplayOrder],
            variableFields: true
        ),
        new(
            AuditAction.DeactivateFloor,
            AuditResourceType.Floor,
            [Status],
            reason: s_reason,
            reference: true
        ),
        new(
            AuditAction.ReactivateFloor,
            AuditResourceType.Floor,
            [Status],
            reason: s_reason,
            reference: true
        ),
    ];
}
