using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Properties.Rooms.Auditing;

public sealed class RoomAuditDefinitions : IAuditDefinitionProvider
{
    public static AuditField<string?> Code { get; } =
        new("Code", AuditVisibilityRequirement.AuditReader, value => value, _ => true);

    public static AuditField<string?> Status { get; } =
        new(
            "Status",
            AuditVisibilityRequirement.AuditReader,
            value => value,
            value => value is null or "available" or "inactive"
        );

    public static AuditOperationDefinition Create { get; } =
        new(
            AuditAction.CreateRoom,
            AuditResourceType.Room,
            [Code, Status],
            requiredCapability: Capabilities.PropertyManage,
            requiresProperty: true
        );

    public IEnumerable<AuditOperationDefinition> Definitions => [Create];
}
