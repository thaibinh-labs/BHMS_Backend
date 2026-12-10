namespace BHMS_Backend.Application.Payments;

public sealed record AllocationInput(Guid InvoiceId, long Amount);

public sealed record PaymentAllocationDto(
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

public sealed record PaymentRefundDto(
    Guid Id,
    long Amount,
    DateOnly RefundDate,
    string Method,
    string? Reference,
    string Reason,
    DateTimeOffset CreatedAt
);

public sealed record PaymentDto(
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
    IReadOnlyList<PaymentAllocationDto> Allocations,
    IReadOnlyList<PaymentRefundDto> Refunds,
    DateTimeOffset Created,
    uint Version
);

public sealed record PaymentSummaryRowDto(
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

/// <summary>What a change returns; the client reloads the payment for the rest.</summary>
public sealed record PaymentChangedDto(Guid Id, uint Version);

/// <summary>Totals of the payments a search matches, for the cashier's end-of-day check.</summary>
public sealed record PaymentTotalsDto(int Count, long Total, long Cash, long BankTransfer);

public sealed record DebtRowDto(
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

public sealed record DebtTotalsDto(int InvoiceCount, long Outstanding, long Overdue);
