namespace BHMS_Backend.Application.Invoices;

public sealed record InvoiceRecipientDto(Guid TenantId, string Name, string? Phone, string? Email);

public sealed record InvoiceLineDto(
    Guid Id,
    string Kind,
    string Month,
    Guid? ServiceId,
    string? Label,
    string? Method,
    string? Description,
    string? Reason,
    long Quantity,
    long? UnitAmount,
    long Amount,
    int? ChargeableDays,
    int? DaysInMonth,
    int? OccupantDays,
    Guid? FinalizedChargeId
);

public sealed record InvoiceAdjustmentDto(
    Guid Id,
    long Amount,
    string Description,
    string Reason,
    DateTimeOffset CreatedAt
);

/// <summary>A month before the invoice in which the Contract was charged but its charges are not final.</summary>
public sealed record InvoiceWarningDto(string Code, string Month);

/// <summary>
/// A payment's allocation to the invoice, or the reversal of one; the amounts add up to what is
/// paid.
/// </summary>
public sealed record InvoiceAllocationDto(
    Guid Id,
    Guid PaymentId,
    string PaymentCode,
    long Amount,
    Guid? ReversesAllocationId,
    bool Reversed,
    string? Reason,
    DateTimeOffset CreatedAt
);

public sealed record InvoiceDto(
    Guid Id,
    Guid ContractId,
    string ContractCode,
    Guid RoomId,
    string RoomCode,
    string Month,
    string? Code,
    string Status,
    bool IsSettlement,
    DateOnly? IssueDate,
    DateOnly DueDate,
    string? Note,
    InvoiceRecipientDto Recipient,
    int? BillingDay,
    long Total,
    long Paid,
    long Outstanding,
    string? SettlementStatus,
    bool Overdue,
    long PriorOutstanding,
    string? CancelReason,
    IReadOnlyList<InvoiceLineDto> Lines,
    IReadOnlyList<InvoiceAdjustmentDto> Adjustments,
    IReadOnlyList<InvoiceAllocationDto> Allocations,
    IReadOnlyList<InvoiceWarningDto> Warnings,
    DateTimeOffset Created,
    DateTimeOffset LastModified,
    uint Version
);

public sealed record InvoiceSummaryDto(
    Guid Id,
    string? Code,
    Guid ContractId,
    string ContractCode,
    Guid RoomId,
    string RoomCode,
    string Month,
    string Status,
    string RecipientName,
    bool IsSettlement,
    DateOnly? IssueDate,
    DateOnly DueDate,
    long Total,
    long Paid,
    long Outstanding,
    string? SettlementStatus,
    bool Overdue,
    uint Version
);

/// <summary>What making a settlement invoice did: the draft and what was settled around it.</summary>
public sealed record InvoiceSettlementDto(
    Guid? InvoiceId,
    uint? Version,
    int CancelledDrafts,
    long ReducedAmount,
    int ReversedAllocations
);

/// <summary>What a change returns; the client reloads the invoice for the rest.</summary>
public sealed record InvoiceChangedDto(Guid Id, uint Version);

/// <summary>Why one Contract of a batch got no draft.</summary>
public sealed record InvoiceDraftFailureDto(
    string Code,
    string Message,
    IReadOnlyList<string> Services
);

/// <summary>The outcome of one Contract in a batch: a new draft, or the reason there is none.</summary>
public sealed record InvoiceDraftResultDto(
    Guid ContractId,
    string? ContractCode,
    Guid? InvoiceId,
    uint? Version,
    InvoiceDraftFailureDto? Failure
);

public sealed record InvoiceDraftsDto(IReadOnlyList<InvoiceDraftResultDto> Results);
