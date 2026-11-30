using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Constants;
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

    /// <summary>The editable profile values an update may name.</summary>
    public const string IdentityDocumentField = nameof(Tenant.IdentityDocument);

    private static readonly string[] s_profileFields =
    [
        nameof(Tenant.FullName),
        nameof(Tenant.Phone),
        nameof(Tenant.Email),
        nameof(Tenant.Gender),
        nameof(Tenant.DateOfBirth),
        nameof(Tenant.PermanentAddress),
        nameof(Tenant.Occupation),
        nameof(Tenant.WorkplaceOrSchool),
        nameof(Tenant.Note),
        nameof(Tenant.EmergencyContact),
        IdentityDocumentField,
    ];

    /// <summary>Comma-separated names of changed profile values, never the values.</summary>
    public static AuditField<string?> ChangedFields { get; } =
        AuditField.NameList("ChangedFields", s_read, s_profileFields);

    public static AuditField<string?> PreviousDocumentNumber { get; } =
        new(
            "PreviousDocumentNumber",
            s_sensitive,
            value => value,
            value => value is null || value.Length <= IdentityDocument.NumberMaxLength,
            allowNullAfter: true
        );

    public static AuditField<string?> Status { get; } =
        AuditField.Text("Status", s_read, [StatusValues.Active, StatusValues.Inactive]);

    /// <summary>Front or back. Never the file content, its name or its type.</summary>
    public static AuditField<string?> Side { get; } =
        AuditField.Text("Side", s_sensitive, AttachmentSide.All);

    private static readonly AuditEntity<Tenant> s_entity = AuditEntity
        .For<Tenant>(AuditResourceType.Tenant, tenant => tenant.Id)
        .Field(HasIdentityDocument, tenant => tenant.IdentityDocument is not null)
        .Field(Status, tenant => tenant.Status.ToCanonicalValue())
        .Names(
            ChangedFields,
            (nameof(Tenant.FullName), tenant => tenant.FullName),
            (nameof(Tenant.Phone), tenant => tenant.Phone),
            (nameof(Tenant.Email), tenant => tenant.Email),
            (nameof(Tenant.Gender), tenant => tenant.Gender),
            (nameof(Tenant.DateOfBirth), tenant => tenant.DateOfBirth),
            (nameof(Tenant.PermanentAddress), tenant => tenant.PermanentAddress),
            (nameof(Tenant.Occupation), tenant => tenant.Occupation),
            (nameof(Tenant.WorkplaceOrSchool), tenant => tenant.WorkplaceOrSchool),
            (nameof(Tenant.Note), tenant => tenant.Note),
            (
                nameof(Tenant.EmergencyContact),
                tenant =>
                    tenant.EmergencyContact is { } contact
                        ? (contact.Name, contact.Relationship, contact.Phone, contact.Email)
                        : null
            ),
            (
                IdentityDocumentField,
                tenant =>
                    tenant.IdentityDocument is { } document
                        ? (document.Type, document.Number, document.IssueDate, document.IssuePlace)
                        : null
            )
        );

    public IEnumerable<AuditEntity> Entities { get; } = [s_entity];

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
            AuditAction.SetTenantStatus,
            AuditResourceType.Tenant,
            [Status],
            reason: AuditReason.Required(s_manage)
        ),
        new(AuditAction.SetTenantAttachment, AuditResourceType.Tenant, [Side]),
        new(AuditAction.RemoveTenantAttachment, AuditResourceType.Tenant, [Side]),
    ];
}
