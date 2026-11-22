using BHMS_Backend.Domain.Constants;

namespace BHMS_Backend.Domain.Occupancies;

public enum OccupancyStatus
{
    Planned,
    Active,
    Ended,
    Cancelled,
}

public static class OccupancyStatusValues
{
    public const string Planned = "planned";
    public const string Active = StatusValues.Active;
    public const string Ended = "ended";
    public const string Cancelled = "cancelled";

    public static IReadOnlyList<string> All { get; } = [Planned, Active, Ended, Cancelled];
}

public static class OccupancyStatusExtensions
{
    public static string ToCanonicalValue(this OccupancyStatus status) =>
        status switch
        {
            OccupancyStatus.Planned => OccupancyStatusValues.Planned,
            OccupancyStatus.Active => OccupancyStatusValues.Active,
            OccupancyStatus.Ended => OccupancyStatusValues.Ended,
            OccupancyStatus.Cancelled => OccupancyStatusValues.Cancelled,
            _ => throw new ArgumentOutOfRangeException(nameof(status)),
        };

    public static OccupancyStatus FromCanonicalValue(string value) =>
        value switch
        {
            OccupancyStatusValues.Planned => OccupancyStatus.Planned,
            OccupancyStatusValues.Active => OccupancyStatus.Active,
            OccupancyStatusValues.Ended => OccupancyStatus.Ended,
            OccupancyStatusValues.Cancelled => OccupancyStatus.Cancelled,
            _ => throw new ArgumentException("Unknown Occupancy status.", nameof(value)),
        };
}
