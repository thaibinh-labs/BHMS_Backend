using BHMS_Backend.Application.Common.Auditing;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Auditing;

public static class BuildingAuditEvents
{
    public static AuditFieldChange[] Created(string code, string status) =>
        [
            BuildingAuditDefinitions.Code.Change(null, code),
            BuildingAuditDefinitions.Status.Change(null, status),
        ];

    public static AuditFieldChange[] StatusChanged(string before, string after) =>
        [BuildingAuditDefinitions.Status.Change(before, after)];

    public static IReadOnlyCollection<AuditFieldChange> Updated(string before, string after) =>
        before == after ? [] : [BuildingAuditDefinitions.Name.Change(before, after)];
}
