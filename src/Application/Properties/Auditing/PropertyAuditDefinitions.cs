using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Auditing;

public sealed class PropertyAuditDefinitions : IAuditDefinitionProvider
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

    public static AuditField<string?> Address { get; } = AuditField.Presence("Address", s_read);

    public static AuditField<string?> Description { get; } =
        AuditField.Presence("Description", s_read);

    private static readonly AuditEntity<Property> s_entity = AuditEntity
        .For<Property>(AuditResourceType.Property, property => property.Id)
        .Reference(property => property.Code?.Value)
        .Field(Code, property => property.Code?.Value)
        .Field(Status, property => property.Status.ToCanonicalValue())
        .Field(Name, property => property.Name)
        .Field(Address, property => property.Address)
        .Field(Description, property => property.Description);

    public IEnumerable<AuditEntity> Entities { get; } = [s_entity];

    public IEnumerable<AuditOperationDefinition> Definitions { get; } =
    [
        new(AuditAction.CreateProperty, AuditResourceType.Property, [Code, Status]),
        new(
            AuditAction.UpdateProperty,
            AuditResourceType.Property,
            [Name, Address, Description],
            variableFields: true
        ),
        new(
            AuditAction.DeactivateProperty,
            AuditResourceType.Property,
            [Status],
            reason: s_reason,
            reference: true
        ),
        new(
            AuditAction.ReactivateProperty,
            AuditResourceType.Property,
            [Status],
            reason: s_reason,
            reference: true
        ),
    ];
}
