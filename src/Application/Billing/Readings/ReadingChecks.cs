using BHMS_Backend.Application.Billing.Messages;
using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Readings;

internal static class ReadingChecks
{
    internal static string OutsideWindow(BillingPeriod period) =>
        MessageText.Format(
            BillingMessages.ReadingOutsideWindow,
            MessageText.Date(period.ReadingWindowStart),
            MessageText.Date(period.ReadingWindowEnd)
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
                    MessageText.Date(previous.ReadingDate)
                )
            );
        }
        if (next is not null && date > next.ReadingDate)
        {
            return (
                ReadingFields.ReadingDate,
                MessageText.Format(
                    BillingMessages.ReadingDateAfterNext,
                    MessageText.Date(next.ReadingDate)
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
    internal static (MeterReading? Previous, MeterReading? Next) Neighbours(
        IEnumerable<MeterReading> official,
        DateOnly date,
        Guid? exclude = null
    )
    {
        var others = official.Where(reading => reading.Id != exclude).ToList();
        var previous = others
            .Where(reading => reading.ReadingDate <= date)
            .OrderByDescending(reading => reading.ReadingDate)
            .ThenByDescending(reading => reading.Value)
            .FirstOrDefault();
        var next = others
            .Where(reading => reading.ReadingDate > date)
            .OrderBy(reading => reading.ReadingDate)
            .ThenBy(reading => reading.Value)
            .FirstOrDefault();
        return (previous, next);
    }

    internal static async Task<(MeterReading? Previous, MeterReading? Next)> NeighboursAsync(
        this IQueryable<MeterReading> readings,
        Guid meterId,
        DateOnly date,
        Guid? exclude,
        CancellationToken cancellationToken
    ) =>
        Neighbours(
            await readings
                .AsNoTracking()
                .Where(reading =>
                    reading.MeterId == meterId && reading.Status == ReadingStatus.Official
                )
                .ToListAsync(cancellationToken),
            date,
            exclude
        );
}
