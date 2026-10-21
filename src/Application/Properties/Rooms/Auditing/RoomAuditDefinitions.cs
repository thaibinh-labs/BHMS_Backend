using System.Globalization;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Rooms.Auditing;

public sealed class RoomAuditDefinitions : IAuditDefinitionProvider
{
    private static readonly AuditVisibilityRequirement s_read =
        AuditVisibilityRequirement.OwnerOrAnyCapability(Capabilities.PropertyRead);
    private static readonly AuditVisibilityRequirement s_manage =
        AuditVisibilityRequirement.OwnerOrAnyCapability(Capabilities.PropertyManage);
    public static AuditField<string?> Code { get; } =
        new("Code", AuditVisibilityRequirement.AuditReader, value => value, _ => true);
    public static AuditField<string?> Status { get; } =
        new(
            "Status",
            AuditVisibilityRequirement.AuditReader,
            value => value,
            value => value is null or "available" or "inactive" or "pending_move_in" or "occupied"
        );
    public static AuditField<string?> TypeLabel { get; } =
        new("TypeLabel", s_read, value => value, _ => true);
    public static AuditField<decimal?> Area { get; } =
        new(
            "Area",
            s_read,
            value => value?.ToString(CultureInfo.InvariantCulture),
            value =>
                value is null
                || decimal.TryParse(
                    value,
                    NumberStyles.Number,
                    CultureInfo.InvariantCulture,
                    out var area
                ) && Room.IsValidArea(area),
            allowNullAfter: true
        );
    public static AuditField<long?> CurrentRentalAmount { get; } =
        new(
            "CurrentRentalAmount",
            s_manage,
            value => value?.ToString(CultureInfo.InvariantCulture),
            value =>
                value is null
                || long.TryParse(
                    value,
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out var amount
                )
                    && amount >= 0
        );
    public static AuditField<int?> Capacity { get; } =
        new("Capacity", s_read, AuditValueFormats.Integer, AuditValueFormats.IsInteger);
    public static AuditField<Guid?> BuildingId { get; } =
        new(
            "BuildingId",
            s_read,
            AuditValueFormats.Identifier,
            AuditValueFormats.IsIdentifier,
            allowNullAfter: true
        );
    public static AuditField<Guid?> FloorId { get; } =
        new(
            "FloorId",
            s_read,
            AuditValueFormats.Identifier,
            AuditValueFormats.IsIdentifier,
            allowNullAfter: true
        );
    public static AuditOperationDefinition Create { get; } =
        new(
            AuditAction.CreateRoom,
            AuditResourceType.Room,
            [Code, Status],
            requiredCapability: Capabilities.PropertyManage,
            requiresProperty: true
        );
    public static AuditOperationDefinition Update { get; } =
        new(
            AuditAction.UpdateRoom,
            AuditResourceType.Room,
            [TypeLabel, Area, CurrentRentalAmount, Capacity, BuildingId, FloorId],
            requiredCapability: Capabilities.PropertyManage,
            variableFields: true,
            requiresProperty: true
        );
    public static AuditOperationDefinition Deactivate { get; } =
        Lifecycle(AuditAction.DeactivateRoom);
    public static AuditOperationDefinition Reactivate { get; } =
        Lifecycle(AuditAction.ReactivateRoom);
    public IEnumerable<AuditOperationDefinition> Definitions =>
        [Create, Update, Deactivate, Reactivate];

    private static AuditOperationDefinition Lifecycle(string action) =>
        new(
            action,
            AuditResourceType.Room,
            [Status],
            hasSafeResourceReference: true,
            businessReason: s_manage,
            requiredCapability: Capabilities.PropertyManage,
            requiresReason: true,
            requiresProperty: true,
            requiresReference: true
        );
}
