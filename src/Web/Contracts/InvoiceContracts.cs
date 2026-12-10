using System.Text.Json.Serialization;

namespace BHMS_Backend.Web.Contracts;

public sealed record GenerateInvoiceDraftsRequest(
    [property: JsonRequired] string Month,
    [property: JsonRequired] IReadOnlyList<Guid> ContractIds
);

public sealed record ManualInvoiceLineRequest(
    [property: JsonRequired] string Kind,
    [property: JsonRequired] string Description,
    [property: JsonRequired] long Amount,
    [property: JsonRequired] string Reason
);

public sealed record SaveInvoiceDraftRequest(
    [property: JsonRequired] DateOnly DueDate,
    string? Note,
    [property: JsonRequired] IReadOnlyList<ManualInvoiceLineRequest> Lines,
    [property: JsonRequired] uint Version
);

public sealed record CancelInvoiceDraftRequest(
    [property: JsonRequired] string Reason,
    [property: JsonRequired] uint Version
);

public sealed record AdjustInvoiceRequest(
    [property: JsonRequired] long Amount,
    [property: JsonRequired] string Description,
    [property: JsonRequired] string Reason,
    [property: JsonRequired] uint Version
);

public sealed record CancelIssuedInvoiceRequest(
    [property: JsonRequired] string Reason,
    [property: JsonRequired] uint Version
);

public sealed record InvoiceAdjustmentResponse(
    Guid Id,
    long Amount,
    string Description,
    string Reason,
    DateTimeOffset CreatedAt
);

public sealed record InvoiceAllocationResponse(
    Guid Id,
    Guid PaymentId,
    string PaymentCode,
    long Amount,
    Guid? ReversesAllocationId,
    bool Reversed,
    string? Reason,
    DateTimeOffset CreatedAt
);

public sealed record CreateSettlementInvoiceRequest([property: JsonRequired] Guid ContractId);

public sealed record InvoiceSettlementResponse(
    Guid? InvoiceId,
    uint? Version,
    int CancelledDrafts,
    long ReducedAmount,
    int ReversedAllocations
);

public sealed record SearchInvoicesRequest(
    string? Code = null,
    string? RoomCode = null,
    Guid? ContractId = null,
    string? Recipient = null,
    string? Month = null,
    string? Status = null,
    DateOnly? DueFrom = null,
    DateOnly? DueTo = null,
    int Page = 1,
    int PageSize = 20
);

public sealed record InvoiceRecipientResponse(
    Guid TenantId,
    string Name,
    string? Phone,
    string? Email
);

public sealed record InvoiceLineResponse(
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

public sealed record InvoiceWarningResponse(string Code, string Month);

public sealed record InvoiceResponse(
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
    InvoiceRecipientResponse Recipient,
    int? BillingDay,
    long Total,
    long Paid,
    long Outstanding,
    string? SettlementStatus,
    bool Overdue,
    long PriorOutstanding,
    string? CancelReason,
    IReadOnlyList<InvoiceLineResponse> Lines,
    IReadOnlyList<InvoiceAdjustmentResponse> Adjustments,
    IReadOnlyList<InvoiceAllocationResponse> Allocations,
    IReadOnlyList<InvoiceWarningResponse> Warnings,
    DateTimeOffset Created,
    DateTimeOffset LastModified,
    uint Version
);

public sealed record InvoiceSummaryResponse(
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

public sealed record InvoiceChangedResponse(Guid Id, uint Version);

public sealed record InvoiceDraftFailureResponse(
    string Code,
    string Message,
    IReadOnlyList<string> Services
);

public sealed record InvoiceDraftResultResponse(
    Guid ContractId,
    string? ContractCode,
    Guid? InvoiceId,
    uint? Version,
    InvoiceDraftFailureResponse? Failure
);

public sealed record InvoiceDraftsResponse(IReadOnlyList<InvoiceDraftResultResponse> Results);
