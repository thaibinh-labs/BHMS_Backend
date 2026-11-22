using System.Text.Json.Serialization;

namespace BHMS_Backend.Web.Contracts;

/// <summary>Only the room, the start date and the primary holder are required in a draft.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateContractRequest(
    [property: JsonRequired] Guid RoomId,
    [property: JsonRequired] DateOnly StartDate,
    [property: JsonRequired] Guid PrimaryContractHolderTenantId,
    DateOnly? PlannedEndDate = null,
    long? RentAmount = null,
    int? BillingDay = null,
    string? ChargeStartBasis = null,
    long? AgreedDepositAmount = null,
    string? TextTerms = null,
    string? Note = null
);

/// <summary>A full replace: every member must be present, and null clears an optional value.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UpdateContractRequest(
    [property: JsonRequired] Guid RoomId,
    [property: JsonRequired] DateOnly StartDate,
    [property: JsonRequired] DateOnly? PlannedEndDate,
    [property: JsonRequired] long RentAmount,
    [property: JsonRequired] int? BillingDay,
    [property: JsonRequired] string? ChargeStartBasis,
    [property: JsonRequired] long? AgreedDepositAmount,
    [property: JsonRequired] string? TextTerms,
    [property: JsonRequired] string? Note,
    [property: JsonRequired] uint Version
);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record OccupantRequest(
    [property: JsonRequired] Guid TenantId,
    DateOnly? PlannedStartDate = null
);

/// <summary>A full replace of the members and the plan of initial Occupants of a draft.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SaveContractParticipantsRequest(
    [property: JsonRequired] Guid PrimaryContractHolderTenantId,
    [property: JsonRequired] IReadOnlyList<Guid> CoTenantIds,
    [property: JsonRequired] IReadOnlyList<OccupantRequest> Occupants,
    [property: JsonRequired] uint Version
);

/// <summary>Reference is required for a bank transfer and optional for cash.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RecordDepositRequest(
    [property: JsonRequired] long Amount,
    [property: JsonRequired] DateOnly CollectedOn,
    [property: JsonRequired] string Method,
    string? Reference = null
);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VoidDepositRequest([property: JsonRequired] string Reason);

/// <summary>Criteria for the Property deposit list; the Property comes from the route.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SearchDepositsRequest(
    Guid? ContractId = null,
    Guid? RoomId = null,
    string? Status = null,
    string? Method = null,
    DateOnly? CollectedFrom = null,
    DateOnly? CollectedTo = null,
    int Page = 1,
    int PageSize = 20
);

/// <summary>Sign and activate. A moveInDate moves everyone in now; without it the Room waits.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ActivateContractRequest(
    [property: JsonRequired] DateOnly SignedOn,
    [property: JsonRequired] uint Version,
    DateOnly? MoveInDate = null
);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ConfirmMoveInRequest(
    [property: JsonRequired] DateOnly MoveInDate,
    [property: JsonRequired] uint Version
);

/// <summary>Cancel a draft or pending Contract; a deposit that stands must be voided first.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CancelContractRequest(
    [property: JsonRequired] string Reason,
    [property: JsonRequired] uint Version
);

/// <summary>Close an active Contract. roomTarget is available, or inactive when they had moved in.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CloseContractRequest(
    [property: JsonRequired] DateOnly ActualEndDate,
    [property: JsonRequired] string RoomTarget,
    [property: JsonRequired] string Reason,
    [property: JsonRequired] uint Version
);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ContractVersionRequest([property: JsonRequired] uint Version);

/// <summary>Criteria travel in the body so a holder name stays out of URLs and access logs.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SearchContractsRequest(
    string? Code = null,
    Guid? RoomId = null,
    string? Status = null,
    string? HolderName = null,
    DateOnly? StartFrom = null,
    DateOnly? StartTo = null,
    int Page = 1,
    int PageSize = 20
);

public sealed record ContractCreatedResponse(Guid Id, Guid PropertyId, string Code, uint Version);

public sealed record ContractUpdatedResponse(
    Guid Id,
    Guid PropertyId,
    string Code,
    string Status,
    uint Version
);

public sealed record ContractSummaryResponse(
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

public sealed record ContractTermsResponse(
    long RentAmount,
    string Currency,
    string BillingCycle,
    int? BillingDay,
    string? ChargeStartBasis,
    long? AgreedDepositAmount,
    string? TextTerms,
    string? Note
);

public sealed record ContractMemberResponse(
    Guid TenantId,
    string FullName,
    string? Phone,
    string? Email,
    string Role,
    bool IsPrimary
);

public sealed record ContractAttachmentResponse(
    Guid Id,
    string ContentType,
    long Size,
    DateTimeOffset UploadedAt
);

public sealed record DepositRecordedResponse(Guid Id, Guid ContractId, string Status);

public sealed record ContractDepositResponse(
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

public sealed record DepositSummaryResponse(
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

public sealed record ContractOccupantResponse(
    Guid TenantId,
    string FullName,
    string Status,
    DateOnly StartDate,
    DateOnly? EndDate
);

/// <summary>
/// <c>members</c> and <c>occupants</c> are omitted (the key is absent) without contract.manage, so a Cashier sees the
/// terms and the holder's phone only. <c>missingTerms</c> lists what a submit still needs.
/// </summary>
public sealed record ContractResponse(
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
    ContractTermsResponse Terms,
    bool TermsLocked,
    IReadOnlyList<ContractDepositResponse> Deposits,
    IReadOnlyList<ContractAttachmentResponse> Attachments,
    IReadOnlyList<string> MissingTerms,
    [property: JsonIgnore] bool CanReadParticipants,
    string? PrimaryHolderPhone,
    [property: SensitiveField] IReadOnlyList<ContractMemberResponse>? Members,
    [property: SensitiveField] IReadOnlyList<ContractOccupantResponse>? Occupants
) : ISensitiveFieldHolder
{
    bool ISensitiveFieldHolder.CanReadSensitive => CanReadParticipants;
}
