using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Tenants.Auditing;

/// <summary>
/// Tenant audit holds ids, flags and field names. The one value it keeps is the previous identity
/// document number, because an update frees that number and audit is its only trace.
/// </summary>
public sealed class TenantAuditDefinitions : IAuditDefinitionProvider
{
    private static readonly AuditVisibilityRequirement s_read =
        AuditVisibilityRequirement.OwnerOrAnyCapability(Capabilities.TenantRead);

    private static readonly AuditVisibilityRequirement s_sensitive =
        AuditVisibilityRequirement.OwnerOrAnyCapability(Capabilities.TenantSensitiveRead);

    private static readonly AuditVisibilityRequirement s_manage =
        AuditVisibilityRequirement.OwnerOrAnyCapability(Capabilities.TenantManage);

    public static AuditField<bool?> HasIdentityDocument { get; } =
        new(
            "HasIdentityDocument",
            s_read,
            value =>
                value is null ? null
                : value.Value ? "true"
                : "false",
            value => value is null or "true" or "false"
        );

    /// <summary>Comma-separated names from <see cref="TenantProfileAuditSnapshot.FieldNames"/>, never values.</summary>
    public static AuditField<string?> ChangedFields { get; } =
        AuditField.NameList("ChangedFields", s_read, TenantProfileAuditSnapshot.FieldNames);

    public static AuditField<string?> PreviousDocumentNumber { get; } =
        new(
            "PreviousDocumentNumber",
            s_sensitive,
            value => value,
            value => value is null || value.Length <= IdentityDocument.NumberMaxLength,
            allowNullAfter: true
        );

    /// <summary>Front or back. Never the file content, its name or its type.</summary>
    public static AuditField<string?> Side { get; } =
        AuditField.Text("Side", s_sensitive, AttachmentSide.All);

    public IEnumerable<AuditOperationDefinition> Definitions { get; } =
    [
        new(AuditAction.CreateTenant, AuditResourceType.Tenant, [HasIdentityDocument]),
        new(
            AuditAction.UpdateTenant,
            AuditResourceType.Tenant,
            [ChangedFields, PreviousDocumentNumber],
            reason: AuditReason.Required(s_manage),
            variableFields: true
        ),
        new(AuditAction.LinkTenant, AuditResourceType.Tenant, []),
        new(
            AuditAction.EndTenantLink,
            AuditResourceType.Tenant,
            [],
            reason: AuditReason.Optional(s_manage)
        ),
        new(
            AuditAction.DeactivateTenant,
            AuditResourceType.Tenant,
            [],
            reason: AuditReason.Required(s_manage)
        ),
        new(
            AuditAction.ReactivateTenant,
            AuditResourceType.Tenant,
            [],
            reason: AuditReason.Required(s_manage)
        ),
        new(AuditAction.SetTenantAttachment, AuditResourceType.Tenant, [Side]),
        new(AuditAction.RemoveTenantAttachment, AuditResourceType.Tenant, [Side]),
    ];
}
