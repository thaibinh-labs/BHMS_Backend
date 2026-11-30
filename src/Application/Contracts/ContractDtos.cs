using BHMS_Backend.Application.Billing.Readings;

namespace BHMS_Backend.Application.Contracts;

/// <summary>Holds no personal data, so the idempotency receipt holds none.</summary>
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
/// is shown to every reader.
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

/// <summary>The money collected for a Contract; the reference is shown to every reader.</summary>
public sealed record ContractDepositDto(
    Guid Id,
    long Amount,
    DateOnly CollectedOn,
    string Method,
    string? Reference,
    string Status,
    string? VoidReason,
    DateTimeOffset? VoidedAt,
    DateTimeOffset RecordedAt
);

/// <summary>What a file is, never its content or where it is stored.</summary>
public sealed record ContractAttachmentDto(
    Guid Id,
    string ContentType,
    long Size,
    DateTimeOffset UploadedAt
);

/// <summary>An opened file. The reader disposes <see cref="Content"/>.</summary>
public sealed record ContractAttachmentFileDto(Stream Content, string ContentType, long Size);

/// <summary>Holds no personal data, so the idempotency receipt holds none.</summary>
public sealed record DepositRecordedDto(Guid Id, Guid ContractId, string Status);

/// <summary>One deposit in the Property list, with the Contract and Room it belongs to.</summary>
public sealed record DepositSummaryDto(
    Guid Id,
    Guid ContractId,
    string ContractCode,
    Guid RoomId,
    string RoomCode,
    long Amount,
    DateOnly CollectedOn,
    string Method,
    string? Reference,
    string Status,
    string? VoidReason,
    DateTimeOffset RecordedAt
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
    string RoomStatus,
    int RoomCapacity,
    int OccupantCount,
    DateOnly? SignedOn,
    DateTimeOffset? SignedAt,
    DateOnly? MovedInOn,
    DateOnly? ActualEndDate,
    string? ClosureReason,
    DateTimeOffset? ClosedAt,
    string? CancelReason,
    DateTimeOffset? CancelledAt,
    IReadOnlyList<string> ActivationBlockers,
    ContractTermsDto Terms,
    bool TermsLocked,
    IReadOnlyList<ContractDepositDto> Deposits,
    IReadOnlyList<ContractAttachmentDto> Attachments,
    IReadOnlyList<string> MissingTerms,
    bool CanReadParticipants,
    string? PrimaryHolderPhone,
    IReadOnlyList<ContractMemberDto>? Members,
    IReadOnlyList<ContractOccupantDto>? Occupants,
    IReadOnlyList<HandoverMeterDto> HandoverMeters
);
