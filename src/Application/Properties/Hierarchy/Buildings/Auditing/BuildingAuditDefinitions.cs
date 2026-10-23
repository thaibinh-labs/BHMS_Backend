using System.Collections.Frozen;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Auditing;

public sealed class BuildingAuditDefinitions : IAuditDefinitionProvider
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

    private static readonly FrozenDictionary<string, AuditOperationDefinition> s_operations =
        Build().ToFrozenDictionary(value => value.Action, StringComparer.Ordinal);

    public IEnumerable<AuditOperationDefinition> Definitions => s_operations.Values;

    public static AuditOperationDefinition For(string action) =>
        s_operations.GetValueOrDefault(action)
        ?? throw new AuditContractViolationException(AuditContractViolationKind.UnknownOperation);

    private static IEnumerable<AuditOperationDefinition> Build()
    {
        yield return new(
            AuditAction.CreateBuilding,
            AuditResourceType.Building,
            [Code, Status],
            requiredCapability: Capabilities.PropertyManage,
            requiresProperty: true
        );
        yield return new(
            AuditAction.UpdateBuilding,
            AuditResourceType.Building,
            [Name],
            requiredCapability: Capabilities.PropertyManage,
            variableFields: true,
            requiresProperty: true
        );
        yield return new(
            AuditAction.DeactivateBuilding,
            AuditResourceType.Building,
            [Status],
            hasSafeResourceReference: true,
            businessReason: s_manage,
            requiredCapability: Capabilities.PropertyManage,
            requiresReason: true,
            requiresProperty: true,
            requiresReference: true
        );
        yield return new(
            AuditAction.ReactivateBuilding,
            AuditResourceType.Building,
            [Status],
            hasSafeResourceReference: true,
            businessReason: s_manage,
            requiredCapability: Capabilities.PropertyManage,
            requiresReason: true,
            requiresProperty: true,
            requiresReference: true
        );
    }
}
