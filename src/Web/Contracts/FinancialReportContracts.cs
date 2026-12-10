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
