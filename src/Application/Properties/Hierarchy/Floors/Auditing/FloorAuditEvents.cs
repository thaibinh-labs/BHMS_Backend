using BHMS_Backend.Application.Common.Auditing;

namespace BHMS_Backend.Application.Properties.Hierarchy.Floors.Auditing;

public static class FloorAuditEvents
{
    public static AuditFieldChange[] Created(string code, string status) =>
        [
            FloorAuditDefinitions.Code.Change(null, code),
            FloorAuditDefinitions.Status.Change(null, status),
        ];

    public static AuditFieldChange[] StatusChanged(string before, string after) =>
        [FloorAuditDefinitions.Status.Change(before, after)];

    public static IReadOnlyCollection<AuditFieldChange> Updated(
        FloorDetailsAuditSnapshot before,
        FloorDetailsAuditSnapshot after
    )
    {
        var changes = new List<AuditFieldChange>();

        if (before.Name != after.Name)
        {
            changes.Add(FloorAuditDefinitions.Name.Change(before.Name, after.Name));
        }

        if (before.DisplayOrder != after.DisplayOrder)
        {
            changes.Add(
                FloorAuditDefinitions.DisplayOrder.Change(before.DisplayOrder, after.DisplayOrder)
            );
        }

        return changes;
    }
}
