namespace BHMS_Backend.Domain.Billing;

/// <summary>
/// One index value of a Meter on a day. A valid reading is official as soon as it is saved; a
/// wrong one is never edited, only superseded by a new reading with a reason.
/// </summary>
public sealed class MeterReading : BaseAuditableEntity
{
    private MeterReading() { }

    public Guid MeterId { get; private set; }
    public ReadingContext Context { get; private set; }
    public DateOnly ReadingDate { get; private set; }
    public long Value { get; private set; }
    public ReadingStatus Status { get; private set; }

    /// <summary>
    /// Checks a new value against the latest official reading of the same Meter: not in the
    /// future, not before it, not lower than it. The same day is allowed.
    /// </summary>
    public static bool IsValidNext(
        DateOnly date,
        long value,
        MeterReading? previous,
        DateOnly today
    ) =>
        value >= 0
        && date <= today
        && (previous is null || (date >= previous.ReadingDate && value >= previous.Value));

    internal static MeterReading Record(
        Guid meterId,
        ReadingContext context,
        DateOnly date,
        long value,
        MeterReading? previous,
        DateOnly today
    )
    {
        if (previous is not null && previous.MeterId != meterId)
        {
            throw new ArgumentException("The previous reading belongs to another Meter.");
        }
        if (!IsValidNext(date, value, previous, today))
        {
            throw new ArgumentException(
                "A reading is not in the future and not before or below the previous one.",
                nameof(value)
            );
        }
        return new MeterReading
        {
            MeterId = meterId,
            Context = context,
            ReadingDate = date,
            Value = value,
            Status = ReadingStatus.Official,
        };
    }
}
