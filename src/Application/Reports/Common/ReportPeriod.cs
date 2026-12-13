using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Reports.Messages;

namespace BHMS_Backend.Application.Reports.Common;

/// <summary>An inclusive range of business dates.</summary>
public sealed record ReportPeriod
{
    public const int MaxDays = 366;
    public const int MaxSeriesMonths = 12;

    private ReportPeriod(DateOnly from, DateOnly to)
    {
        From = from;
        To = to;
    }

    public DateOnly From { get; }

    public DateOnly To { get; }

    public int Days => To.DayNumber - From.DayNumber + 1;

    /// <summary>The period of the same length that ends the day before this one starts.</summary>
    public ReportPeriod Previous => new(From.AddDays(-Days), From.AddDays(-1));

    public static Result<ReportPeriod> Create(DateOnly? from, DateOnly? to)
    {
        var errors = new Dictionary<string, string[]>();
        if (from is null)
        {
            errors[ReportFields.From] = [CommonMessages.ValueRequired];
        }
        if (to is null)
        {
            errors[ReportFields.To] = [CommonMessages.ValueRequired];
        }
        if (errors.Count == 0)
        {
            var period = new ReportPeriod(from!.Value, to!.Value);
            if (period.To < period.From)
            {
                errors[ReportFields.To] = [ReportMessages.PeriodOrder];
            }
            else if (period.Days > MaxDays)
            {
                errors[ReportFields.To] =
                [
                    MessageText.Format(ReportMessages.PeriodTooLong, MaxDays),
                ];
            }
            else
            {
                return Result<ReportPeriod>.Success(period);
            }
        }
        return Result<ReportPeriod>.Failure(ApplicationErrors.Validation(errors));
    }

    /// <summary>The calendar months of a series: whole months, ending with the month of today.</summary>
    public static Result<ReportPeriod> ForMonths(int months, DateOnly today)
    {
        if (months is < 1 or > MaxSeriesMonths)
        {
            return Result<ReportPeriod>.Failure(
                ApplicationErrors.Validation(
                    ReportFields.Months,
                    MessageText.Format(CommonMessages.InclusiveRange, 1, MaxSeriesMonths)
                )
            );
        }
        var last = new DateOnly(today.Year, today.Month, 1).AddMonths(1).AddDays(-1);
        var first = new DateOnly(today.Year, today.Month, 1).AddMonths(1 - months);
        return Result<ReportPeriod>.Success(new(first, last));
    }
}
