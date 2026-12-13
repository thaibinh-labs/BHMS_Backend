using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Reports.Common;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Reports;

public sealed class ReportPeriodTests
{
    private static readonly DateOnly s_start = new(2026, 1, 1);

    [Test]
    public void A_range_with_both_ends_is_accepted_and_counts_both_days()
    {
        var result = ReportPeriod.Create(s_start, s_start.AddDays(9));

        result.IsSuccess.ShouldBeTrue();
        result.Value.Days.ShouldBe(10);
        ReportPeriod.Create(s_start, s_start).Value.Days.ShouldBe(1);
    }

    [Test]
    public void A_missing_end_is_a_field_error()
    {
        var result = ReportPeriod.Create(s_start, null);

        result.Error.Kind.ShouldBe(ApplicationErrorKind.Validation);
        result.Error.FieldErrors.Keys.ShouldBe(["to"]);
    }

    [Test]
    public void Both_ends_missing_are_reported_together()
    {
        ReportPeriod
            .Create(null, null)
            .Error.FieldErrors.Keys.ShouldBe(["from", "to"], ignoreOrder: true);
    }

    [Test]
    public void An_inverted_range_is_a_field_error()
    {
        var result = ReportPeriod.Create(s_start, s_start.AddDays(-1));

        result.Error.Kind.ShouldBe(ApplicationErrorKind.Validation);
        result.Error.FieldErrors.Keys.ShouldBe(["to"]);
    }

    [Test]
    public void The_longest_period_is_366_days()
    {
        ReportPeriod.Create(s_start, s_start.AddDays(365)).IsSuccess.ShouldBeTrue();

        var result = ReportPeriod.Create(s_start, s_start.AddDays(366));

        result.Error.Kind.ShouldBe(ApplicationErrorKind.Validation);
        result.Error.FieldErrors.Keys.ShouldBe(["to"]);
    }

    [Test]
    public void The_previous_period_has_the_same_length_and_ends_the_day_before()
    {
        var period = ReportPeriod.Create(new(2026, 3, 10), new(2026, 3, 19)).Value;

        period.Previous.From.ShouldBe(new(2026, 2, 28));
        period.Previous.To.ShouldBe(new(2026, 3, 9));
        period.Previous.Days.ShouldBe(period.Days);
    }

    [Test]
    public void A_series_covers_whole_calendar_months_ending_with_this_one()
    {
        var period = ReportPeriod.ForMonths(12, new(2026, 12, 10)).Value;

        period.From.ShouldBe(new(2026, 1, 1));
        period.To.ShouldBe(new(2026, 12, 31));
        ReportPeriod.ForMonths(1, new(2026, 2, 10)).Value.To.ShouldBe(new(2026, 2, 28));
        ReportPeriod.ForMonths(3, new(2026, 2, 10)).Value.From.ShouldBe(new(2025, 12, 1));
    }

    [TestCase(0)]
    [TestCase(13)]
    [TestCase(-1)]
    public void A_series_outside_one_to_twelve_months_is_a_field_error(int months)
    {
        var result = ReportPeriod.ForMonths(months, new(2026, 12, 10));

        result.Error.Kind.ShouldBe(ApplicationErrorKind.Validation);
        result.Error.FieldErrors.Keys.ShouldBe(["months"]);
    }

    [Test]
    public void The_longest_series_fits_the_period_cap()
    {
        ReportPeriod
            .ForMonths(12, new(2028, 12, 1))
            .Value.Days.ShouldBeLessThanOrEqualTo(ReportPeriod.MaxDays);
    }
}
