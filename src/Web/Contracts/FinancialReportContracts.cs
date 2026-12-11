namespace BHMS_Backend.Web.Contracts;

public sealed record FinancialSummaryRequest(
    IReadOnlyList<Guid>? PropertyIds = null,
    DateOnly? From = null,
    DateOnly? To = null,
    bool Compare = false
);

public sealed record RevenueSeriesRequest(
    IReadOnlyList<Guid>? PropertyIds = null,
    int Months = 6,
    DateOnly? To = null
);

public sealed record DebtBreakdownRequest(IReadOnlyList<Guid>? PropertyIds = null);

public sealed record RevenueFiguresResponse(long Gross, long Refunded, long Net);

public sealed record PeriodChangeResponse(long Previous, long Delta, decimal? Percent);

public sealed record RevenueComparisonResponse(
    PeriodChangeResponse Gross,
    PeriodChangeResponse Refunded,
    PeriodChangeResponse Net,
    PeriodChangeResponse Invoiced
);

public sealed record DebtFiguresResponse(
    int InvoiceCount,
    long Outstanding,
    long Overdue,
    long NotYetDue
);

public sealed record DepositFiguresResponse(int HeldCount, long HeldTotal);

public sealed record UnallocatedFiguresResponse(int PaymentCount, long Amount);

public sealed record FinancialFiguresResponse(
    RevenueFiguresResponse Revenue,
    long Invoiced,
    DebtFiguresResponse Debt,
    DepositFiguresResponse Deposits,
    UnallocatedFiguresResponse Unallocated
);

public sealed record FinancialPropertyResponse(
    Guid PropertyId,
    string Code,
    string Name,
    FinancialFiguresResponse Figures
);

public sealed record RevenueMethodResponse(string Method, RevenueFiguresResponse Revenue);

public sealed record DateRangeResponse(DateOnly From, DateOnly To);

public sealed record FinancialSummaryResponse(
    DateTimeOffset GeneratedAt,
    IReadOnlyList<Guid> PropertyIds,
    DateRangeResponse Period,
    DateRangeResponse? PreviousPeriod,
    FinancialFiguresResponse Totals,
    RevenueComparisonResponse? Comparison,
    IReadOnlyList<FinancialPropertyResponse> Properties,
    IReadOnlyList<RevenueMethodResponse> Methods
);

public sealed record RevenueMonthResponse(
    string Month,
    RevenueFiguresResponse Revenue,
    long Invoiced
);

public sealed record RevenueSeriesResponse(
    DateTimeOffset GeneratedAt,
    IReadOnlyList<Guid> PropertyIds,
    IReadOnlyList<RevenueMonthResponse> Months
);

public sealed record DebtBucketsResponse(long Days1To7, long Days8To30, long Over30Days);

public sealed record DebtRoomResponse(
    Guid PropertyId,
    string PropertyCode,
    Guid RoomId,
    string RoomCode,
    long Outstanding,
    int InvoiceCount
);

public sealed record DebtBreakdownResponse(
    DateTimeOffset GeneratedAt,
    IReadOnlyList<Guid> PropertyIds,
    DebtFiguresResponse Debt,
    DebtBucketsResponse Overdue,
    IReadOnlyList<DebtRoomResponse> TopRooms
);

public sealed record SearchRevenueRequest(
    IReadOnlyList<Guid>? PropertyIds = null,
    DateOnly? From = null,
    DateOnly? To = null,
    string? Kind = null,
    string? Method = null,
    DateTimeOffset? GeneratedAt = null,
    int Page = 1,
    int PageSize = 20
);

public sealed record SearchFinancialDebtRequest(
    IReadOnlyList<Guid>? PropertyIds = null,
    Guid? ContractId = null,
    Guid? RoomId = null,
    string? RoomCode = null,
    bool? OverdueOnly = null,
    string? Bucket = null,
    string? Recipient = null,
    DateOnly? DueFrom = null,
    DateOnly? DueTo = null,
    long? MinOutstanding = null,
    long? MaxOutstanding = null,
    DateTimeOffset? GeneratedAt = null,
    int Page = 1,
    int PageSize = 20
);

public sealed record SearchHeldDepositsRequest(
    IReadOnlyList<Guid>? PropertyIds = null,
    Guid? ContractId = null,
    Guid? RoomId = null,
    DateTimeOffset? GeneratedAt = null,
    int Page = 1,
    int PageSize = 20
);

/// <summary>A drilldown page; <c>OutOfDate</c> is true when its records changed after the requested <c>generatedAt</c>.</summary>
public sealed record FinancialPageResponse<T>(
    DateTimeOffset GeneratedAt,
    IReadOnlyList<Guid> PropertyIds,
    IReadOnlyList<T> Items,
    int TotalCount,
    int Page,
    int PageSize,
    bool OutOfDate
);

public sealed record RevenueRowResponse(
    string Kind,
    Guid Id,
    Guid? PaymentId,
    Guid PropertyId,
    string PropertyCode,
    string PropertyName,
    DateOnly Date,
    string Code,
    string? Method,
    string? Reference,
    string? Counterparty,
    string? RoomCode,
    long Amount
);

public sealed record FinancialDebtRowResponse(
    Guid InvoiceId,
    string Code,
    Guid PropertyId,
    string PropertyCode,
    string PropertyName,
    Guid ContractId,
    string ContractCode,
    Guid RoomId,
    string RoomCode,
    string? RecipientName,
    string Month,
    DateOnly DueDate,
    long Total,
    long Paid,
    long Outstanding,
    string SettlementStatus,
    bool Overdue,
    int OverdueDays
);

public sealed record DepositRowResponse(
    Guid Id,
    Guid PropertyId,
    string PropertyCode,
    string PropertyName,
    Guid ContractId,
    string ContractCode,
    string ContractStatus,
    Guid RoomId,
    string RoomCode,
    DateOnly CollectedOn,
    string Method,
    long Amount,
    string Status
);
