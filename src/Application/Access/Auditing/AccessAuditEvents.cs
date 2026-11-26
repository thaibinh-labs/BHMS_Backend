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
}
