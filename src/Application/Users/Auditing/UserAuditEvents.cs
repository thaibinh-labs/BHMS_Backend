using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Users.Auditing;

public static class UserAuditEvents
{
    public static AuditEventDraft Succeeded(
        AuditActorSnapshot actor,
        AuditOperationDefinition operation,
        Guid userId,
        string? reason,
        IReadOnlyCollection<AuditFieldChange> changes
    ) =>
        AuditEventFactory.Succeeded(
            operation,
            actor,
            userId,
            null,
            changes,
            reason,
            workflowReference: operation.Action == AuditAction.CreateUser
                ? $"user-onboarding:{userId:D}"
                : null
        );

    public static AuditFieldChange[] Created(
        bool isOwner,
        IEnumerable<PropertyAccessAssignment> assignments
    ) =>
        [
            UserAuditDefinitions.IsActive.Change(null, true),
            UserAuditDefinitions.IsGlobalOwner.Change(null, isOwner),
            UserAuditDefinitions.Profile.Change(null, UserAuditMarkers.Created),
            UserAuditDefinitions.Assignments.Change(null, assignments),
        ];

    public static AuditFieldChange[] ProfileChanged() =>
        [UserAuditDefinitions.DisplayName.Change(null, UserAuditMarkers.Changed)];

    public static AuditFieldChange[] StatusChanged(bool before, bool after) =>
        [UserAuditDefinitions.IsActive.Change(before, after)];

    public static AuditEventDraft Bootstrap(Guid userId, string role) =>
        AuditEventFactory.Succeeded(
            UserAuditDefinitions.For(AuditAction.BootstrapOwner),
            AuditActorSnapshot.System,
            userId,
            null,
            [
                UserAuditDefinitions.IsActive.Change(null, true),
                UserAuditDefinitions.Role.Change(null, role),
            ]
        );
}
