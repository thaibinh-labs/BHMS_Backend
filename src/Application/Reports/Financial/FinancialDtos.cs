namespace BHMS_Backend.Application.Reports.Financial;

public sealed record RevenueFiguresDto(long Gross, long Refunded, long Net)
{
    public static RevenueFiguresDto Of(long gross, long refunded) =>
        new(gross, refunded, gross - refunded);
}

/// <summary>A figure against the period before it; no percent when that period was 0.</summary>
public sealed record PeriodChangeDto(long Previous, long Delta, decimal? Percent)
{
    public static PeriodChangeDto Of(long current, long previous) =>
        new(
            previous,
            current - previous,
            previous == 0
                ? null
                : Math.Round(
                    (current - previous) * 100m / previous,
                    2,
                    MidpointRounding.AwayFromZero
                )
        );
}

public sealed record RevenueComparisonDto(
    PeriodChangeDto Gross,
    PeriodChangeDto Refunded,
    PeriodChangeDto Net,
    PeriodChangeDto Invoiced
);

public sealed record DebtFiguresDto(
    int InvoiceCount,
    long Outstanding,
    long Overdue,
    long NotYetDue
);

public sealed record DepositFiguresDto(int HeldCount, long HeldTotal);

public sealed record UnallocatedFiguresDto(int PaymentCount, long Amount);

public sealed record FinancialFiguresDto(
    RevenueFiguresDto Revenue,
    long Invoiced,
    DebtFiguresDto Debt,
    DepositFiguresDto Deposits,
    UnallocatedFiguresDto Unallocated
);

public sealed record FinancialPropertyDto(
    Guid PropertyId,
    string Code,
    string Name,
    FinancialFiguresDto Figures
);

public sealed record RevenueMethodDto(string Method, RevenueFiguresDto Revenue);

public sealed record DateRangeDto(DateOnly From, DateOnly To);

public sealed record FinancialSummaryDto(
    DateTimeOffset GeneratedAt,
    IReadOnlyList<Guid> PropertyIds,
    DateRangeDto Period,
    DateRangeDto? PreviousPeriod,
    FinancialFiguresDto Totals,
    RevenueComparisonDto? Comparison,
    IReadOnlyList<FinancialPropertyDto> Properties,
    IReadOnlyList<RevenueMethodDto> Methods
);

public sealed record RevenueMonthDto(string Month, RevenueFiguresDto Revenue, long Invoiced);

public sealed record RevenueSeriesDto(
    DateTimeOffset GeneratedAt,
    IReadOnlyList<Guid> PropertyIds,
    IReadOnlyList<RevenueMonthDto> Months
);

public sealed record DebtBucketsDto(long Days1To7, long Days8To30, long Over30Days);

public sealed record DebtRoomDto(
    Guid PropertyId,
    string PropertyCode,
    Guid RoomId,
    string RoomCode,
    long Outstanding,
    int InvoiceCount
);

public sealed record DebtBreakdownDto(
    DateTimeOffset GeneratedAt,
    IReadOnlyList<Guid> PropertyIds,
    DebtFiguresDto Debt,
    DebtBucketsDto Overdue,
    IReadOnlyList<DebtRoomDto> TopRooms
);

internal static class FinancialSum
{
    /// <summary>The totals are the sum of their parts, so a breakdown always reconciles.</summary>
    internal static FinancialFiguresDto Of(IEnumerable<FinancialFiguresDto> parts)
    {
        var list = parts.ToList();
        var outstanding = list.Sum(part => part.Debt.Outstanding);
        var overdue = list.Sum(part => part.Debt.Overdue);
        return new(
            RevenueFiguresDto.Of(
                list.Sum(part => part.Revenue.Gross),
                list.Sum(part => part.Revenue.Refunded)
            ),
            list.Sum(part => part.Invoiced),
            new(
                list.Sum(part => part.Debt.InvoiceCount),
                outstanding,
                overdue,
                outstanding - overdue
            ),
            new(
                list.Sum(part => part.Deposits.HeldCount),
                list.Sum(part => part.Deposits.HeldTotal)
            ),
            new(
                list.Sum(part => part.Unallocated.PaymentCount),
                list.Sum(part => part.Unallocated.Amount)
            )
        );
    }
}
