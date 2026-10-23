using System.Collections.Frozen;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Auditing;

public sealed class PropertyAuditDefinitions : IAuditDefinitionProvider
{
    private static readonly AuditVisibilityRequirement s_read =
        AuditVisibilityRequirement.OwnerOrAnyCapability(Capabilities.PropertyRead);

    private static readonly AuditVisibilityRequirement s_manage =
        AuditVisibilityRequirement.OwnerOrAnyCapability(Capabilities.PropertyManage);

    public static AuditField<string?> Code { get; } =
        new("Code", AuditVisibilityRequirement.AuditReader, value => value, _ => true);

    public static AuditField<string?> Status { get; } =
        new(
            "Status",
            AuditVisibilityRequirement.AuditReader,
            value => value,
            value => value is null || PropertyStatusExtensions.TryFromCanonicalValue(value, out _)
        );

    public static AuditField<string?> Name { get; } =
        new("Name", s_read, value => value, _ => true);

    public static AuditField<string?> Address { get; } =
        new(
            "Address",
            s_read,
            AuditValueFormats.Presence,
            _ => true,
            [AuditValueFormats.Set, AuditValueFormats.Unset]
        );

    public static AuditField<string?> Description { get; } =
        new(
            "Description",
            s_read,
            AuditValueFormats.Presence,
            _ => true,
            [AuditValueFormats.Set, AuditValueFormats.Unset]
        );

    private static readonly FrozenDictionary<string, AuditOperationDefinition> s_operations =
        Build().ToFrozenDictionary(value => value.Action, StringComparer.Ordinal);

    public IEnumerable<AuditOperationDefinition> Definitions => s_operations.Values;

    public static AuditOperationDefinition For(string action) =>
        s_operations.GetValueOrDefault(action)
        ?? throw new AuditContractViolationException(AuditContractViolationKind.UnknownOperation);

    private static IEnumerable<AuditOperationDefinition> Build()
    {
        yield return new(
            AuditAction.CreateProperty,
            AuditResourceType.Property,
            [Code, Status],
            requiredCapability: Capabilities.PropertyCreate,
            requiresProperty: true
        );
        yield return new(
            AuditAction.UpdateProperty,
            AuditResourceType.Property,
            [Name, Address, Description],
            requiredCapability: Capabilities.PropertyManage,
            variableFields: true,
            requiresProperty: true
        );
        yield return new(
            AuditAction.DeactivateProperty,
            AuditResourceType.Property,
            [Status],
            hasSafeResourceReference: true,
            businessReason: s_manage,
            requiredCapability: Capabilities.PropertyCreate,
            requiresReason: true,
            requiresProperty: true,
            requiresReference: true
        );
        yield return new(
            AuditAction.ReactivateProperty,
            AuditResourceType.Property,
            [Status],
            hasSafeResourceReference: true,
            businessReason: s_manage,
            requiredCapability: Capabilities.PropertyCreate,
            requiresReason: true,
            requiresProperty: true,
            requiresReference: true
        );
    }
}
