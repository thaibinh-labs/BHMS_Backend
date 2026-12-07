using System.Text.Json.Serialization;

namespace BHMS_Backend.Web.Contracts;

public sealed record AllocationRequest(
    [property: JsonRequired] Guid InvoiceId,
    [property: JsonRequired] long Amount
);

public sealed record RecordPaymentRequest(
    Guid? ContractId,
    [property: JsonRequired] long Amount,
    [property: JsonRequired] DateOnly PaymentDate,
    [property: JsonRequired] string Method,
    string? Reference,
    string? Note,
    [property: JsonRequired] IReadOnlyList<AllocationRequest> Allocations
);

public sealed record AllocatePaymentRequest(
    [property: JsonRequired] IReadOnlyList<AllocationRequest> Allocations,
    [property: JsonRequired] uint Version
);

public sealed record ReversePaymentAllocationRequest(
    [property: JsonRequired] string Reason,
    [property: JsonRequired] uint Version
);

public sealed record ReplacementPaymentRequest(
    [property: JsonRequired] long Amount,
    [property: JsonRequired] DateOnly PaymentDate,
    [property: JsonRequired] string Method,
    string? Reference,
    string? Note,
    [property: JsonRequired] IReadOnlyList<AllocationRequest> Allocations
);

public sealed record VoidPaymentRequest(
    [property: JsonRequired] string Reason,
    [property: JsonRequired] uint Version,
    ReplacementPaymentRequest? Replacement
);

public sealed record RefundPaymentRequest(
    [property: JsonRequired] long Amount,
    [property: JsonRequired] DateOnly RefundDate,
    [property: JsonRequired] string Method,
    string? Reference,
    [property: JsonRequired] string Reason,
    [property: JsonRequired] uint Version
);

public sealed record SearchPaymentsRequest(
    Guid? ContractId = null,
    string? Code = null,
    DateOnly? From = null,
    DateOnly? To = null,
    string? Method = null,
    bool? UnallocatedOnly = null,
    string? Status = null,
    int Page = 1,
    int PageSize = 20
);

public sealed record PaymentTotalsRequest(
    Guid? ContractId = null,
    string? Code = null,
    DateOnly? From = null,
    DateOnly? To = null,
    string? Method = null,
    bool? UnallocatedOnly = null,
    string? Status = null
);

public sealed record SearchDebtRequest(
    Guid? ContractId = null,
    string? RoomCode = null,
    bool? OverdueOnly = null,
    string? Recipient = null,
    DateOnly? DueFrom = null,
    DateOnly? DueTo = null,
    long? MinOutstanding = null,
    long? MaxOutstanding = null,
    int Page = 1,
    int PageSize = 20
);

public sealed record DebtTotalsRequest(
    Guid? ContractId = null,
    string? RoomCode = null,
    bool? OverdueOnly = null,
    string? Recipient = null,
    DateOnly? DueFrom = null,
    DateOnly? DueTo = null,
    long? MinOutstanding = null,
    long? MaxOutstanding = null
);

public sealed record PaymentAllocationResponse(
    Guid Id,
    Guid InvoiceId,
    string? InvoiceCode,
    string RoomCode,
    long Amount,
    Guid? ReversesAllocationId,
    bool Reversed,
    string? Reason,
    DateTimeOffset CreatedAt
);

public sealed record PaymentRefundResponse(
    Guid Id,
    long Amount,
    DateOnly RefundDate,
    string Method,
    string? Reference,
    string Reason,
    DateTimeOffset CreatedAt
);

public sealed record PaymentResponse(
    Guid Id,
    string Code,
    Guid? ContractId,
    string? ContractCode,
    long Amount,
    long Allocated,
    long Refunded,
    long Unallocated,
    DateOnly PaymentDate,
    string Method,
    string? Reference,
    string? Note,
    string Status,
    DateTimeOffset? VoidedAt,
    string? VoidReason,
    Guid? ReplacesPaymentId,
    Guid? ReplacedByPaymentId,
    IReadOnlyList<PaymentAllocationResponse> Allocations,
    IReadOnlyList<PaymentRefundResponse> Refunds,
    DateTimeOffset Created,
    uint Version
);

public sealed record PaymentSummaryResponse(
    Guid Id,
    string Code,
    Guid? ContractId,
    string? ContractCode,
    long Amount,
    long Unallocated,
    DateOnly PaymentDate,
    string Method,
    string? Reference,
    string Status
);

public sealed record PaymentChangedResponse(Guid Id, uint Version);

public sealed record PaymentTotalsResponse(int Count, long Total, long Cash, long BankTransfer);

public sealed record DebtRowResponse(
    Guid InvoiceId,
    string Code,
    Guid ContractId,
    string ContractCode,
    string RoomCode,
    string RecipientName,
    string Month,
    DateOnly DueDate,
    long Total,
    long Paid,
    long Outstanding,
    string SettlementStatus,
    bool Overdue
);

public sealed record DebtTotalsResponse(int InvoiceCount, long Outstanding, long Overdue);
