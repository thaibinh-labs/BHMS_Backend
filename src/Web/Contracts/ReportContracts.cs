namespace BHMS_Backend.Web.Contracts;

public sealed record OperationalSummaryRequest(IReadOnlyList<Guid>? PropertyIds = null);

public sealed record SearchOperationalRoomsRequest(
    IReadOnlyList<Guid>? PropertyIds = null,
    Guid? BuildingId = null,
    Guid? FloorId = null,
    string? TypeLabel = null,
    string? Status = null,
    int Page = 1,
    int PageSize = 20
);

public sealed record SearchOperationalContractsRequest(
    IReadOnlyList<Guid>? PropertyIds = null,
    Guid? RoomId = null,
    DateOnly? StartFrom = null,
    DateOnly? StartTo = null,
    bool? EndingSoon = null,
    int Page = 1,
    int PageSize = 20
);

public sealed record SearchOperationalOccupantsRequest(
    IReadOnlyList<Guid>? PropertyIds = null,
    Guid? RoomId = null,
    int Page = 1,
    int PageSize = 20
);

public sealed record OperationalFiguresResponse(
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

public sealed record OperationalPropertyResponse(
    Guid PropertyId,
    string Code,
    string Name,
    OperationalFiguresResponse Figures
);

public sealed record OperationalSummaryResponse(
    DateTimeOffset GeneratedAt,
    IReadOnlyList<Guid> PropertyIds,
    OperationalFiguresResponse Totals,
    IReadOnlyList<OperationalPropertyResponse> Properties
);

public sealed record ReportPageResponse<T>(
    DateTimeOffset GeneratedAt,
    IReadOnlyList<Guid> PropertyIds,
    IReadOnlyList<T> Items,
    int TotalCount,
    int Page,
    int PageSize
);

public sealed record OperationalRoomRowResponse(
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

public sealed record OperationalContractRowResponse(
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

public sealed record OperationalOccupantRowResponse(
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
