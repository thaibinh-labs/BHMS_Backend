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

    private static readonly AuditReason s_reason = AuditReason.Required(s_manage);

    public static AuditField<string?> Code { get; } =
        AuditField.Text("Code", AuditVisibilityRequirement.AuditReader);

    public static AuditField<string?> Status { get; } =
        AuditField.Canonical<RoomStatus>(
            "Status",
            AuditVisibilityRequirement.AuditReader,
            RoomStatusExtensions.TryFromCanonicalValue
        );

    public static AuditField<string?> TypeLabel { get; } = AuditField.Text("TypeLabel", s_read);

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

    public static AuditField<int?> Capacity { get; } = AuditField.Integer("Capacity", s_read);

    public static AuditField<Guid?> BuildingId { get; } =
        AuditField.Identifier("BuildingId", s_read, allowNullAfter: true);

    public static AuditField<Guid?> FloorId { get; } =
        AuditField.Identifier("FloorId", s_read, allowNullAfter: true);

    private static readonly AuditEntity<Room> s_entity = AuditEntity
        .For<Room>(AuditResourceType.Room, room => room.Id)
        .Reference(room => room.Code?.Value)
        .Field(Code, room => room.Code?.Value)
        .Field(Status, room => room.Status.ToCanonicalValue())
        .Field(TypeLabel, room => room.TypeLabel)
        .Field(Area, room => room.Area)
        .Field(CurrentRentalAmount, room => room.CurrentRentalPrice?.Amount)
        .Field(Capacity, room => room.Capacity)
        .Field(BuildingId, room => room.BuildingId)
        .Field(FloorId, room => room.FloorId);

    public IEnumerable<AuditEntity> Entities { get; } = [s_entity];

    public IEnumerable<AuditOperationDefinition> Definitions { get; } =
    [
        new(AuditAction.CreateRoom, AuditResourceType.Room, [Code, Status]),
        new(
            AuditAction.UpdateRoom,
            AuditResourceType.Room,
            [TypeLabel, Area, CurrentRentalAmount, Capacity, BuildingId, FloorId],
            variableFields: true
        ),
        new(
            AuditAction.DeactivateRoom,
            AuditResourceType.Room,
            [Status],
            reason: s_reason,
            reference: true
        ),
        new(
            AuditAction.ReactivateRoom,
            AuditResourceType.Room,
            [Status],
            reason: s_reason,
            reference: true
        ),
    ];
}
