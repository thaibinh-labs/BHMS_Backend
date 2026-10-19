using BHMS_Backend.Application.Common.Auditing;

namespace BHMS_Backend.Application.Access.Auditing;

public static class AccessAuditEvents
{
    public static AuditFieldChange[] UserAccess(
        UserAccessAuditSnapshot before,
        UserAccessAuditSnapshot after
    ) =>
        [
            AccessAuditDefinitions.IsGlobalOwner.Change(before.IsGlobalOwner, after.IsGlobalOwner),
            AccessAuditDefinitions.Assignments.Change(before.Assignments, after.Assignments),
        ];

    public static AuditFieldChange[] MemberAccess(
        MemberAccessAuditSnapshot before,
        MemberAccessAuditSnapshot after
    ) =>
        [
            AccessAuditDefinitions.RoleId.Change(before.RoleId, after.RoleId),
            AccessAuditDefinitions.Grants.Change(before.Grants, after.Grants),
        ];

    public static AuditFieldChange[] RoleCreated(IEnumerable<string> capabilities) =>
        [AccessAuditDefinitions.CapabilitiesField.Change(null, capabilities)];

    public static AuditFieldChange[] RoleChanged(
        RoleAuditSnapshot before,
        RoleAuditSnapshot after
    ) =>
        [
            AccessAuditDefinitions.CapabilitiesField.Change(
                before.Capabilities,
                after.Capabilities
            ),
            AccessAuditDefinitions.IsActive.Change(before.IsActive, after.IsActive),
        ];

    public static AuditFieldChange[] Reset(IEnumerable<Guid> ids) =>
        [AccessAuditDefinitions.DeactivatedStaffIds.Change(null, ids)];
}
