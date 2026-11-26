using BHMS_Backend.Application.Common.Auditing;

namespace BHMS_Backend.Application.Access.Auditing;

public static class AccessAuditEvents
{
    /// <summary>Audit values are canonical, so an equal before and after means nothing changed.</summary>
    public static bool HasChanges(IEnumerable<AuditFieldChange> changes) =>
        changes.Any(change => change.Before != change.After);

    public static AuditFieldChange[] UserAccess(
        UserAccessAuditSnapshot before,
        UserAccessAuditSnapshot after
    ) =>
        [
            AccessAuditDefinitions.IsGlobalOwner.Change(before.IsGlobalOwner, after.IsGlobalOwner),
            AccessAuditDefinitions.Assignments.Change(before.Assignments, after.Assignments),
        ];
}
