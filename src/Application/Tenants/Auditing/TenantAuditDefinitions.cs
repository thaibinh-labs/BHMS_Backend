using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Tenants.Auditing;

/// <summary>Tenant audit holds ids and flags only, never a name, phone, document number or other value.</summary>
public sealed class TenantAuditDefinitions : IAuditDefinitionProvider
{
    public static AuditField<bool?> HasIdentityDocument { get; } =
        new(
            "HasIdentityDocument",
            AuditVisibilityRequirement.OwnerOrAnyCapability(Capabilities.TenantRead),
            value =>
                value is null ? null
                : value.Value ? "true"
                : "false",
            value => value is null or "true" or "false"
        );

    public static AuditOperationDefinition Create { get; } =
        new(
            AuditAction.CreateTenant,
            AuditResourceType.Tenant,
            [HasIdentityDocument],
            requiredCapability: Capabilities.TenantManage,
            requiresProperty: true
        );

    public IEnumerable<AuditOperationDefinition> Definitions => [Create];
}
