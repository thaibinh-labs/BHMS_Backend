using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Access.Auditing;

public sealed class AccessAuditDefinitions : IAuditDefinitionProvider
{
    /// <summary>Who may read the actors of audit events: account administration.</summary>
    public static AuditVisibilityRequirement ActorRead { get; } =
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

    public IEnumerable<AuditOperationDefinition> Definitions { get; } =
    [
        new(
            AuditAction.ReplaceUserAccess,
            AuditResourceType.User,
            [IsGlobalOwner, Assignments],
            AuditOperationScope.Global
        ),
    ];
}
