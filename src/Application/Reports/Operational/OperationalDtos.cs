using BHMS_Backend.Application.Reports.Common;

namespace BHMS_Backend.Application.Reports.Operational;

public sealed record OperationalFiguresDto(
    int TotalRooms,
    int RentableRooms,
    int AvailableRooms,
    int OccupiedRooms,
    int PendingMoveInRooms,
    int InactiveRooms,
    decimal OccupancyRate,
    int ActiveContracts,
    int ContractsEndingSoon,
    int CurrentOccupants
);

public sealed record OperationalPropertyDto(
    Guid PropertyId,
    string Code,
    string Name,
    OperationalFiguresDto Figures
);

public sealed record OperationalSummaryDto(
    DateTimeOffset GeneratedAt,
    IReadOnlyList<Guid> PropertyIds,
    OperationalFiguresDto Totals,
    IReadOnlyList<OperationalPropertyDto> Properties
);

public sealed record OperationalRoomRowDto(
    Guid Id,
    Guid PropertyId,
    string PropertyCode,
    string PropertyName,
    string Code,
    string? BuildingCode,
    string? BuildingName,
    string? FloorCode,
    string? FloorName,
    string TypeLabel,
    int Capacity,
    string Status,
    int CurrentOccupantCount
);

public sealed record OperationalContractRowDto(
    Guid Id,
    Guid PropertyId,
    string PropertyCode,
    string PropertyName,
    string Code,
    Guid RoomId,
    string RoomCode,
    string? HolderName,
    DateOnly StartDate,
    DateOnly? PlannedEndDate,
    string Status
);

public sealed record OperationalOccupantRowDto(
    Guid Id,
    Guid PropertyId,
    string PropertyCode,
    string PropertyName,
    Guid TenantId,
    string? TenantName,
    string? TenantPhone,
    Guid RoomId,
    string RoomCode,
    Guid ContractId,
    string ContractCode,
    DateOnly StartDate
);

/// <summary>The raw counts of one Property or of a whole selection; the rate comes from the sums.</summary>
internal sealed record OperationalCounts(
    int Total,
    int Available,
    int Occupied,
    int PendingMoveIn,
    int Inactive,
    int ActiveContracts,
    int EndingSoon,
    int Occupants
)
{
    internal static OperationalCounts Empty { get; } = new(0, 0, 0, 0, 0, 0, 0, 0);

    internal static OperationalCounts Sum(IEnumerable<OperationalCounts> counts) =>
        counts.Aggregate(Empty, (sum, item) => sum + item);

    public static OperationalCounts operator +(OperationalCounts left, OperationalCounts right) =>
        new(
            left.Total + right.Total,
            left.Available + right.Available,
            left.Occupied + right.Occupied,
            left.PendingMoveIn + right.PendingMoveIn,
            left.Inactive + right.Inactive,
            left.ActiveContracts + right.ActiveContracts,
            left.EndingSoon + right.EndingSoon,
            left.Occupants + right.Occupants
        );

    internal OperationalFiguresDto ToFigures()
    {
        var rentable = Available + Occupied + PendingMoveIn;
        return new(
            Total,
            rentable,
            Available,
            Occupied,
            PendingMoveIn,
            Inactive,
            OccupancyRate.Of(Occupied, rentable),
            ActiveContracts,
            EndingSoon,
            Occupants
        );
    }
}
