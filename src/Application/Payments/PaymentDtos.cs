namespace BHMS_Backend.Application.Payments;

public sealed record AllocationInput(Guid InvoiceId, long Amount);

public sealed record PaymentAllocationDto(
    Guid InvoiceId,
    string? InvoiceCode,
    string RoomCode,
    long Amount,
    DateTimeOffset CreatedAt
);

public sealed record PaymentDto(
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
    IReadOnlyList<PaymentAllocationDto> Allocations,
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
    string? Reference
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
