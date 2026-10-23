using System.Collections.Frozen;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Users.Auditing;

public sealed class UserAuditDefinitions : IAuditDefinitionProvider
{
    public static AuditField<bool?> IsActive { get; } =
        new(
            "IsActive",
            AuditVisibilityRequirement.Owner,
            AuditValueFormats.Boolean,
            AuditValueFormats.IsBoolean
        );

    public static AuditField<bool?> IsGlobalOwner { get; } =
        new(
            "IsGlobalOwner",
            AuditVisibilityRequirement.Owner,
            AuditValueFormats.Boolean,
            AuditValueFormats.IsBoolean
        );

    public static AuditField<string?> Role { get; } =
        new("Role", AuditVisibilityRequirement.Owner, value => value, _ => true);

    public static AuditField<string?> Profile { get; } =
        new(
            "Profile",
            AuditVisibilityRequirement.Owner,
            value => value,
            _ => true,
            [UserAuditMarkers.Created]
        );

    public static AuditField<string?> DisplayName { get; } =
        new(
            "DisplayName",
            AuditVisibilityRequirement.Owner,
            value => value,
            _ => true,
            [UserAuditMarkers.Changed]
        );

    public static AuditField<IEnumerable<PropertyAccessAssignment>?> Assignments { get; } =
        new(
            "Assignments",
            AuditVisibilityRequirement.Owner,
            AuditValueFormats.Assignments,
            AuditValueFormats.IsAssignments
        );

    private static readonly FrozenDictionary<string, AuditOperationDefinition> s_operations =
        Build().ToFrozenDictionary(value => value.Action, StringComparer.Ordinal);

    public IEnumerable<AuditOperationDefinition> Definitions => s_operations.Values;

    public static AuditOperationDefinition For(string action) =>
        s_operations.GetValueOrDefault(action)
        ?? throw new AuditContractViolationException(AuditContractViolationKind.UnknownOperation);

    private static IEnumerable<AuditOperationDefinition> Build()
    {
        var owner = AuditVisibilityRequirement.Owner;
        yield return new(
            AuditAction.BootstrapOwner,
            AuditResourceType.User,
            [IsActive, Role],
            globalOnly: true
        );
        yield return new(
            AuditAction.CreateUser,
            AuditResourceType.User,
            [IsActive, IsGlobalOwner, Profile, Assignments],
            businessReason: owner,
            requiredCapability: Capabilities.AccessUsersManage,
            requiresReason: true,
            globalOnly: true
        );
        yield return new(
            AuditAction.UpdateUserProfile,
            AuditResourceType.User,
            [DisplayName],
            businessReason: owner,
            requiredCapability: Capabilities.AccessUsersManage,
            requiresReason: true,
            globalOnly: true
        );
        yield return new(
            AuditAction.SetUserStatus,
            AuditResourceType.User,
            [IsActive],
            businessReason: owner,
            requiredCapability: Capabilities.AccessUsersManage,
            requiresReason: true,
            globalOnly: true
        );
        yield return new(
            AuditAction.ResetUserPassword,
            AuditResourceType.User,
            [],
            businessReason: owner,
            requiredCapability: Capabilities.AccessUsersManage,
            requiresReason: true,
            globalOnly: true
        );
        yield return new(
            AuditAction.ChangeUserPassword,
            AuditResourceType.User,
            [],
            globalOnly: true
        );
    }
}
