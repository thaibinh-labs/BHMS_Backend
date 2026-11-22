namespace BHMS_Backend.Application.Contracts;

/// <summary>Holds no personal data, so the idempotency receipt holds none (DEC-079).</summary>
public sealed record ContractCreatedDto(Guid Id, Guid PropertyId, string Code, uint Version);

/// <summary>What a change returns; the client loads the detail for the rest.</summary>
public sealed record ContractUpdatedDto(
    Guid Id,
    Guid PropertyId,
    string Code,
    string Status,
    uint Version
);

/// <summary>
/// One row of the list. The holder name is null unless the caller has contract.manage; the phone
/// is shown to every reader (DEC-086).
/// </summary>
public sealed record ContractSummaryDto(
    Guid Id,
    string Code,
    Guid RoomId,
    string RoomCode,
    string Status,
    DateOnly StartDate,
    DateOnly? PlannedEndDate,
    long RentAmount,
    string? HolderName,
    string? HolderPhone,
    uint Version
);

public sealed record ContractTermsDto(
    long RentAmount,
    string Currency,
    string BillingCycle,
    int? BillingDay,
    string? ChargeStartBasis,
    long? AgreedDepositAmount,
    string? TextTerms,
    string? Note
);

public sealed record ContractMemberDto(
    Guid TenantId,
    string FullName,
    string? Phone,
    string? Email,
    string Role,
    bool IsPrimary
);

public sealed record ContractOccupantDto(
    Guid TenantId,
    string FullName,
    string Status,
    DateOnly StartDate,
    DateOnly? EndDate
);

/// <summary>
/// Members and Occupants are null unless the caller has contract.manage (<see cref="CanReadParticipants"/>);
/// Web then omits them. The primary holder's phone is always there.
/// </summary>
public sealed record ContractDto(
    Guid Id,
    Guid PropertyId,
    string Code,
    string Status,
    uint Version,
    DateTimeOffset CreatedAt,
    Guid RoomId,
    string RoomCode,
    DateOnly StartDate,
    DateOnly? PlannedEndDate,
    int RoomCapacity,
    int OccupantCount,
    ContractTermsDto Terms,
    IReadOnlyList<string> MissingTerms,
    bool CanReadParticipants,
    string? PrimaryHolderPhone,
    IReadOnlyList<ContractMemberDto>? Members,
    IReadOnlyList<ContractOccupantDto>? Occupants
);
