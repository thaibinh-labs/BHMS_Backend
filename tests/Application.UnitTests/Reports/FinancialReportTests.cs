using BHMS_Backend.Application.Reports.Financial;
using BHMS_Backend.Application.Reports.Financial.Queries.GetDebtBreakdown;
using BHMS_Backend.Application.Reports.Financial.Queries.GetFinancialSummary;
using BHMS_Backend.Application.Reports.Financial.Queries.GetRevenueSeries;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Reports;

public sealed class FinancialReportTests
{
    private static readonly DateOnly s_today = new(2026, 12, 10);

    [Test]
    public void NetRevenueIsCollectedLessRefunded()
    {
        var figures = RevenueFiguresDto.Of(1_000_000, 200_000);

        figures.Net.ShouldBe(800_000);
    }

    [Test]
    public void ThePreviousPeriodChangeGivesTheDeltaAndThePercentOfThePreviousValue()
    {
        var change = PeriodChangeDto.Of(1_000_000, 800_000);

        change.Previous.ShouldBe(800_000);
        change.Delta.ShouldBe(200_000);
        change.Percent.ShouldBe(25m);
    }

    [Test]
    public void AFallingFigureHasANegativeDeltaAndPercent()
    {
        var change = PeriodChangeDto.Of(600_000, 800_000);

        change.Delta.ShouldBe(-200_000);
        change.Percent.ShouldBe(-25m);
    }

    [Test]
    public void ThereIsNoPercentWhenThePreviousValueIsZero()
    {
        var change = PeriodChangeDto.Of(500_000, 0);

        change.Delta.ShouldBe(500_000);
        change.Percent.ShouldBeNull();
        PeriodChangeDto.Of(0, 0).Percent.ShouldBeNull();
    }

    [Test]
    public void ThePercentIsRoundedToTwoDecimals()
    {
        PeriodChangeDto.Of(1, 3).Percent.ShouldBe(-66.67m);
    }

    [Test]
    public void TheBucketEdgesFallOnTheSeventhAndThirtiethDayBeforeToday()
    {
        // 7 days overdue is the oldest due date of the first bucket, 8 days opens the second.
        FinancialRules.OldestDueDateOfFirstBucket(s_today).ShouldBe(s_today.AddDays(-7));
        FinancialRules.OldestDueDateOfSecondBucket(s_today).ShouldBe(s_today.AddDays(-30));
    }

    [Test]
    public void TotalsAreTheSumOfTheirPartsAndNotYetDueIsOutstandingLessOverdue()
    {
        var first = Figures(100, 40, 10, 0);
        var second = Figures(200, 100, 100, 3);

        var total = FinancialSum.Of([first, second]);

        total.Revenue.Gross.ShouldBe(300);
        total.Debt.Outstanding.ShouldBe(140);
        total.Debt.Overdue.ShouldBe(110);
        total.Debt.NotYetDue.ShouldBe(30);
        total.Unallocated.PaymentCount.ShouldBe(3);
    }

    private static FinancialFiguresDto Figures(
        long gross,
        long outstanding,
        long overdue,
        int unallocated
    ) =>
        new(
            RevenueFiguresDto.Of(gross, 0),
            0,
            new(1, outstanding, overdue, outstanding - overdue),
            new(0, 0),
            new(unallocated, 0)
        );

    [Test]
    public void AReportSelectionMayNotHoldMoreThanFiftyPropertiesOrAnEmptyId()
    {
        var many = Enumerable.Range(0, 51).Select(_ => Guid.NewGuid()).ToList();

        new GetFinancialSummaryQueryValidator()
            .Validate(new GetFinancialSummaryQuery(many))
            .IsValid.ShouldBeFalse();
        new GetRevenueSeriesQueryValidator()
            .Validate(new GetRevenueSeriesQuery([Guid.Empty]))
            .IsValid.ShouldBeFalse();
        new GetDebtBreakdownQueryValidator()
            .Validate(new GetDebtBreakdownQuery())
            .IsValid.ShouldBeTrue();
    }
}
