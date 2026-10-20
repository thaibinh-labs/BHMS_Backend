namespace BHMS_Backend.Domain.Properties;

public enum RoomStatus
{
    Available,
    PendingMoveIn,
    Occupied,
    Inactive,
}

public static class RoomStatusExtensions
{
    public static string ToCanonicalValue(this RoomStatus status) =>
        status switch
        {
            RoomStatus.Available => "available",
            RoomStatus.PendingMoveIn => "pending_move_in",
            RoomStatus.Occupied => "occupied",
            RoomStatus.Inactive => "inactive",
            _ => throw new ArgumentOutOfRangeException(nameof(status)),
        };

    public static RoomStatus FromCanonicalValue(string value) =>
        value switch
        {
            "available" => RoomStatus.Available,
            "pending_move_in" => RoomStatus.PendingMoveIn,
            "occupied" => RoomStatus.Occupied,
            "inactive" => RoomStatus.Inactive,
            _ => throw new ArgumentException("Unknown Room status.", nameof(value)),
        };
}
