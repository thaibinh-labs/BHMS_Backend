using BHMS_Backend.Application.Billing.Messages;
using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Readings;

internal static class ReadingChecks
{
    internal static string OutsideWindow(BillingPeriod period) =>
        MessageText.Format(
            BillingMessages.ReadingOutsideWindow,
            period.ReadingWindowStart.ToString("yyyy-MM-dd"),
            period.ReadingWindowEnd.ToString("yyyy-MM-dd")
        );

    /// <summary>
    /// The first neighbour rule a reading breaks, as (field, message), or null when it fits
    /// between its official neighbours.
    /// </summary>
    internal static (string Field, string Message)? Problem(
        DateOnly date,
        long value,
        MeterReading? previous,
        MeterReading? next
    )
    {
        if (previous is not null && date < previous.ReadingDate)
        {
            return (
                ReadingFields.ReadingDate,
                MessageText.Format(
                    BillingMessages.ReadingDateInvalid,
                    previous.ReadingDate.ToString("yyyy-MM-dd")
                )
            );
        }
        if (next is not null && date > next.ReadingDate)
        {
            return (
                ReadingFields.ReadingDate,
                MessageText.Format(
                    BillingMessages.ReadingDateAfterNext,
                    next.ReadingDate.ToString("yyyy-MM-dd")
                )
            );
        }
        if (previous is not null && value < previous.Value)
        {
            return (
                ReadingFields.Value,
                MessageText.Format(BillingMessages.ReadingValueBelowPrevious, previous.Value)
            );
        }
        if (next is not null && value > next.Value)
        {
            return (
                ReadingFields.Value,
                MessageText.Format(BillingMessages.ReadingValueAboveNext, next.Value)
            );
        }
        return null;
    }

    /// <summary>
    /// The official readings of a Meter just before and just after a date, leaving one reading
    /// out when it is being corrected. Values never fall, so the value breaks a tie on one day.
    /// </summary>
    internal static async Task<(MeterReading? Previous, MeterReading? Next)> NeighboursAsync(
        this IQueryable<MeterReading> readings,
        Guid meterId,
        DateOnly date,
        Guid? exclude,
        CancellationToken cancellationToken
    )
    {
        var official = readings
            .AsNoTracking()
            .Where(reading =>
                reading.MeterId == meterId
                && reading.Status == ReadingStatus.Official
                && reading.Id != exclude
            );
        var previous = await official
            .Where(reading => reading.ReadingDate <= date)
            .OrderByDescending(reading => reading.ReadingDate)
            .ThenByDescending(reading => reading.Value)
            .FirstOrDefaultAsync(cancellationToken);
        var next = await official
            .Where(reading => reading.ReadingDate > date)
            .OrderBy(reading => reading.ReadingDate)
            .ThenBy(reading => reading.Value)
            .FirstOrDefaultAsync(cancellationToken);
        return (previous, next);
    }
}
