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

public sealed record SearchPaymentsRequest(
    Guid? ContractId = null,
    string? Code = null,
    DateOnly? From = null,
    DateOnly? To = null,
    string? Method = null,
    bool? UnallocatedOnly = null,
    int Page = 1,
    int PageSize = 20
);

public sealed record PaymentTotalsRequest(
    Guid? ContractId = null,
    string? Code = null,
    DateOnly? From = null,
    DateOnly? To = null,
    string? Method = null,
    bool? UnallocatedOnly = null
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
    Guid InvoiceId,
    string? InvoiceCode,
    string RoomCode,
    long Amount,
    DateTimeOffset CreatedAt
);

public sealed record PaymentResponse(
    Guid Id,
    string Code,
    Guid? ContractId,
    string? ContractCode,
    long Amount,
    long Allocated,
    long Unallocated,
    DateOnly PaymentDate,
    string Method,
    string? Reference,
    string? Note,
    IReadOnlyList<PaymentAllocationResponse> Allocations,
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
    string? Reference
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
