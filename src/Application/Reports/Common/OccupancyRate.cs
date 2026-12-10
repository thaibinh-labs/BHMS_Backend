namespace BHMS_Backend.Application.Reports.Common;

public static class OccupancyRate
{
    /// <summary>Occupied over rentable Rooms as a percentage; no rentable Room is 0, not an error.</summary>
    public static decimal Of(int occupied, int rentable) =>
        rentable == 0
            ? 0
            : Math.Round(occupied * 100m / rentable, 2, MidpointRounding.AwayFromZero);
}
