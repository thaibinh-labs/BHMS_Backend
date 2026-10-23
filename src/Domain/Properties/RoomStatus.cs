using BHMS_Backend.Domain.Constants;

namespace BHMS_Backend.Domain.Properties;

public enum RoomStatus
{
    Available,
    PendingMoveIn,
    Occupied,
    Inactive,
}

public static class RoomStatusValues
{
    public const string Available = "available";
    public const string PendingMoveIn = "pending_move_in";
    public const string Occupied = "occupied";
}

public static class RoomStatusExtensions
{
    public static string ToCanonicalValue(this RoomStatus status) =>
        status switch
        {
            RoomStatus.Available => RoomStatusValues.Available,
            RoomStatus.PendingMoveIn => RoomStatusValues.PendingMoveIn,
            RoomStatus.Occupied => RoomStatusValues.Occupied,
            RoomStatus.Inactive => StatusValues.Inactive,
            _ => throw new ArgumentOutOfRangeException(nameof(status)),
        };

    public static RoomStatus FromCanonicalValue(string value) =>
        value switch
        {
            RoomStatusValues.Available => RoomStatus.Available,
            RoomStatusValues.PendingMoveIn => RoomStatus.PendingMoveIn,
            RoomStatusValues.Occupied => RoomStatus.Occupied,
            StatusValues.Inactive => RoomStatus.Inactive,
            _ => throw new ArgumentException("Unknown Room status.", nameof(value)),
        };

    public static bool TryFromCanonicalValue(string? value, out RoomStatus status)
    {
        switch (value)
        {
            case RoomStatusValues.Available:
                status = RoomStatus.Available;
                return true;
            case RoomStatusValues.PendingMoveIn:
                status = RoomStatus.PendingMoveIn;
                return true;
            case RoomStatusValues.Occupied:
                status = RoomStatus.Occupied;
                return true;
            case StatusValues.Inactive:
                status = RoomStatus.Inactive;
                return true;
            default:
                status = default;
                return false;
        }
    }
}
