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
    private static readonly AuditVisibilityRequirement s_manage =
        AuditVisibilityRequirement.OwnerOrAnyCapability(Capabilities.TenantManage);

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

    /// <summary>Comma-separated names from <see cref="TenantProfileAuditSnapshot.FieldNames"/>, never values.</summary>
    public static AuditField<string?> ChangedFields { get; } =
        new(
            "ChangedFields",
            AuditVisibilityRequirement.OwnerOrAnyCapability(Capabilities.TenantRead),
            value => value,
            value =>
                value is null
                || value
                    .Split(',')
                    .All(name =>
                        TenantProfileAuditSnapshot.FieldNames.Contains(name, StringComparer.Ordinal)
                    )
        );

    public static AuditField<string?> PreviousDocumentNumber { get; } =
        new(
            "PreviousDocumentNumber",
            AuditVisibilityRequirement.OwnerOrAnyCapability(Capabilities.TenantSensitiveRead),
            value => value,
            value => value is null || value.Length <= IdentityDocument.NumberMaxLength,
            allowNullAfter: true
        );

    /// <summary>Front or back. Never the file content, its name or its type.</summary>
    public static AuditField<string?> Side { get; } =
        new(
            "Side",
            AuditVisibilityRequirement.OwnerOrAnyCapability(Capabilities.TenantSensitiveRead),
            value => value,
            value => value is null || AttachmentSide.IsValid(value),
            AttachmentSide.All
        );

    public static AuditOperationDefinition Create { get; } =
        new(
            AuditAction.CreateTenant,
            AuditResourceType.Tenant,
            [HasIdentityDocument],
            requiredCapability: Capabilities.TenantManage,
            requiresProperty: true
        );

    public static AuditOperationDefinition Update { get; } =
        new(
            AuditAction.UpdateTenant,
            AuditResourceType.Tenant,
            [ChangedFields, PreviousDocumentNumber],
            businessReason: s_manage,
            requiredCapability: Capabilities.TenantManage,
            variableFields: true,
            requiresReason: true,
            requiresProperty: true
        );

    public static AuditOperationDefinition Link { get; } =
        new(
            AuditAction.LinkTenant,
            AuditResourceType.Tenant,
            [],
            requiredCapability: Capabilities.TenantManage,
            requiresProperty: true
        );

    public static AuditOperationDefinition EndLink { get; } =
        new(
            AuditAction.EndTenantLink,
            AuditResourceType.Tenant,
            [],
            businessReason: s_manage,
            requiredCapability: Capabilities.TenantManage,
            allowsReason: true,
            requiresProperty: true
        );

    public static AuditOperationDefinition Deactivate { get; } =
        new(
            AuditAction.DeactivateTenant,
            AuditResourceType.Tenant,
            [],
            businessReason: s_manage,
            requiredCapability: Capabilities.TenantManage,
            requiresReason: true,
            requiresProperty: true
        );

    public static AuditOperationDefinition Reactivate { get; } =
        new(
            AuditAction.ReactivateTenant,
            AuditResourceType.Tenant,
            [],
            businessReason: s_manage,
            requiredCapability: Capabilities.TenantManage,
            requiresReason: true,
            requiresProperty: true
        );

    public static AuditOperationDefinition SetAttachment { get; } =
        new(
            AuditAction.SetTenantAttachment,
            AuditResourceType.Tenant,
            [Side],
            requiredCapability: Capabilities.TenantManage,
            requiresProperty: true
        );

    public static AuditOperationDefinition RemoveAttachment { get; } =
        new(
            AuditAction.RemoveTenantAttachment,
            AuditResourceType.Tenant,
            [Side],
            requiredCapability: Capabilities.TenantManage,
            requiresProperty: true
        );

    public IEnumerable<AuditOperationDefinition> Definitions =>
        [Create, Update, Link, EndLink, Deactivate, Reactivate, SetAttachment, RemoveAttachment];
}
