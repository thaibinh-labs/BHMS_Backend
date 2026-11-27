using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Access.Auditing;

public sealed class AccessAuditDefinitions : IAuditDefinitionProvider
{
    public static AuditVisibilityRequirement RoleRead { get; } =
        AuditVisibilityRequirement.OwnerOrAnyCapability(
            Capabilities.AccessRolesManage,
            Capabilities.AccessUsersManage
        );

    private static readonly AuditVisibilityRequirement s_memberRead =
        AuditVisibilityRequirement.OwnerOrAnyCapability(Capabilities.AccessUsersManage);

    public static AuditField<bool?> IsGlobalOwner { get; } =
        AuditField.Boolean("IsGlobalOwner", AuditVisibilityRequirement.Owner);

    public static AuditField<IEnumerable<PropertyAccessAssignment>?> Assignments { get; } =
        new(
            "Assignments",
            AuditVisibilityRequirement.Owner,
            AuditValueFormats.Assignments,
            AuditValueFormats.IsAssignments
        );

    public static AuditField<Guid?> RoleId { get; } =
        AuditField.Identifier("RoleId", s_memberRead, allowNullAfter: true);

    public static AuditField<IEnumerable<string>?> Grants { get; } =
        new(
            "Grants",
            s_memberRead,
            AuditValueFormats.Capabilities,
            AuditValueFormats.IsCapabilities
        );

    public static AuditField<IEnumerable<string>?> CapabilitiesField { get; } =
        new(
            "Capabilities",
            RoleRead,
            AuditValueFormats.Capabilities,
            AuditValueFormats.IsCapabilities
        );

    public static AuditField<bool?> IsActive { get; } = AuditField.Boolean("IsActive", RoleRead);

    public IEnumerable<AuditOperationDefinition> Definitions { get; } =
    [
        new(
            AuditAction.ReplaceUserAccess,
            AuditResourceType.User,
            [IsGlobalOwner, Assignments],
            AuditOperationScope.Global
        ),
        new(AuditAction.ReplacePropertyAccess, AuditResourceType.User, [RoleId, Grants]),
        new(AuditAction.CreateRole, AuditResourceType.Role, [CapabilitiesField]),
        new(
            AuditAction.SetRoleCapabilities,
            AuditResourceType.Role,
            [CapabilitiesField, IsActive],
            AuditOperationScope.Any
        ),
    ];
}
