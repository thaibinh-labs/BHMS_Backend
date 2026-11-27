using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Users.Auditing;

public sealed class UserAuditDefinitions : IAuditDefinitionProvider
{
    private static readonly AuditVisibilityRequirement s_owner = AuditVisibilityRequirement.Owner;

    private static readonly AuditReason s_reason = AuditReason.Required(s_owner);

    public static AuditField<bool?> IsActive { get; } = AuditField.Boolean("IsActive", s_owner);

    public static AuditField<bool?> IsGlobalOwner { get; } =
        AuditField.Boolean("IsGlobalOwner", s_owner);

    public static AuditField<string?> Role { get; } = AuditField.Text("Role", s_owner);

    public static AuditField<string?> Profile { get; } =
        AuditField.Text("Profile", s_owner, [UserAuditMarkers.Created]);

    public static AuditField<string?> DisplayName { get; } =
        AuditField.Text("DisplayName", s_owner, [UserAuditMarkers.Changed]);

    public static AuditField<IEnumerable<PropertyAccessAssignment>?> Assignments { get; } =
        new("Assignments", s_owner, AuditValueFormats.Assignments, AuditValueFormats.IsAssignments);

    /// <summary>The changes of the first Owner, created by the system at startup.</summary>
    public static AuditFieldChange[] Bootstrapped(string role) =>
        [IsActive.Change(null, true), Role.Change(null, role)];

    public IEnumerable<AuditOperationDefinition> Definitions { get; } =
    [
        new(
            AuditAction.BootstrapOwner,
            AuditResourceType.User,
            [IsActive, Role],
            AuditOperationScope.Global
        ),
        new(
            AuditAction.CreateUser,
            AuditResourceType.User,
            [IsActive, IsGlobalOwner, Profile, Assignments],
            AuditOperationScope.Global,
            s_reason
        ),
        new(
            AuditAction.UpdateUserProfile,
            AuditResourceType.User,
            [DisplayName],
            AuditOperationScope.Global,
            s_reason
        ),
        new(
            AuditAction.SetUserStatus,
            AuditResourceType.User,
            [IsActive],
            AuditOperationScope.Global,
            s_reason
        ),
        new(
            AuditAction.ResetUserPassword,
            AuditResourceType.User,
            [],
            AuditOperationScope.Global,
            s_reason
        ),
        new(AuditAction.ChangeUserPassword, AuditResourceType.User, [], AuditOperationScope.Global),
    ];
}
