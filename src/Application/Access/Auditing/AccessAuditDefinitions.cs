using System.Collections.Frozen;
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
        new(
            "IsGlobalOwner",
            AuditVisibilityRequirement.Owner,
            AuditValueFormats.Boolean,
            AuditValueFormats.IsBoolean
        );

    public static AuditField<IEnumerable<PropertyAccessAssignment>?> Assignments { get; } =
        new(
            "Assignments",
            AuditVisibilityRequirement.Owner,
            AuditValueFormats.Assignments,
            AuditValueFormats.IsAssignments
        );

    public static AuditField<IEnumerable<Guid>?> DeactivatedStaffIds { get; } =
        new(
            "DeactivatedStaffIds",
            AuditVisibilityRequirement.Owner,
            AuditValueFormats.Identifiers,
            AuditValueFormats.IsIdentifiers
        );

    public static AuditField<Guid?> RoleId { get; } =
        new(
            "RoleId",
            s_memberRead,
            AuditValueFormats.Identifier,
            AuditValueFormats.IsIdentifier,
            allowNullAfter: true
        );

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

    public static AuditField<bool?> IsActive { get; } =
        new("IsActive", RoleRead, AuditValueFormats.Boolean, AuditValueFormats.IsBoolean);

    private static readonly FrozenDictionary<string, AuditOperationDefinition> s_operations =
        Build().ToFrozenDictionary(value => value.Action, StringComparer.Ordinal);

    public IEnumerable<AuditOperationDefinition> Definitions => s_operations.Values;

    public static AuditOperationDefinition For(string action) =>
        s_operations.GetValueOrDefault(action)
        ?? throw new AuditContractViolationException(AuditContractViolationKind.UnknownOperation);

    private static IEnumerable<AuditOperationDefinition> Build()
    {
        yield return new(
            AuditAction.ReplaceUserAccess,
            AuditResourceType.User,
            [IsGlobalOwner, Assignments],
            requiredCapability: Capabilities.AccessUsersManage,
            globalOnly: true
        );
        yield return new(
            AuditAction.ResetDevelopmentAccess,
            AuditResourceType.User,
            [DeactivatedStaffIds],
            requiredCapability: Capabilities.AccessUsersManage,
            globalOnly: true
        );
        yield return new(
            AuditAction.ReplacePropertyAccess,
            AuditResourceType.User,
            [RoleId, Grants],
            requiredCapability: Capabilities.AccessUsersManage,
            requiresProperty: true
        );
        yield return new(
            AuditAction.CreateRole,
            AuditResourceType.Role,
            [CapabilitiesField],
            requiredCapability: Capabilities.AccessRolesManage,
            requiresProperty: true
        );
        yield return new(
            AuditAction.SetRoleCapabilities,
            AuditResourceType.Role,
            [CapabilitiesField, IsActive],
            requiredCapability: Capabilities.AccessRolesManage
        );
    }
}
