using BHMS_Backend.Application.Common.Auditing;

namespace BHMS_Backend.Application.Properties.Auditing;

public static class PropertyAuditEvents
{
    public static AuditFieldChange[] Created(string code, string status) =>
        [
            PropertyAuditDefinitions.Code.Change(null, code),
            PropertyAuditDefinitions.Status.Change(null, status),
        ];

    public static AuditFieldChange[] StatusChanged(string before, string after) =>
        [PropertyAuditDefinitions.Status.Change(before, after)];

    public static IReadOnlyCollection<AuditFieldChange> Updated(
        PropertyDetailsAuditSnapshot before,
        PropertyDetailsAuditSnapshot after
    )
    {
        var changes = new List<AuditFieldChange>();

        if (!string.Equals(before.Name, after.Name, StringComparison.Ordinal))
        {
            changes.Add(PropertyAuditDefinitions.Name.Change(before.Name, after.Name));
        }

        if (!string.Equals(before.Address, after.Address, StringComparison.Ordinal))
        {
            changes.Add(PropertyAuditDefinitions.Address.Change(before.Address, after.Address));
        }

        if (!string.Equals(before.Description, after.Description, StringComparison.Ordinal))
        {
            changes.Add(
                PropertyAuditDefinitions.Description.Change(before.Description, after.Description)
            );
        }

        return changes;
    }
}
