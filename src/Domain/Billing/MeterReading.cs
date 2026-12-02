namespace BHMS_Backend.Domain.Billing;

/// <summary>
/// One index value of a Meter on a day. A valid reading is official as soon as it is saved; a
/// wrong one is never edited, only superseded by a new reading with a reason.
/// </summary>
public sealed class MeterReading : BaseAuditableEntity
{
    public const int ReasonMaxLength = 500;

    private MeterReading() { }

    public Guid MeterId { get; private set; }
    public ReadingContext Context { get; private set; }
    public DateOnly ReadingDate { get; private set; }
    public long Value { get; private set; }
    public ReadingStatus Status { get; private set; }

    /// <summary>The period a periodic reading closes; absent for every other context.</summary>
    public Guid? BillingPeriodId { get; private set; }

    /// <summary>Why this reading corrects an earlier one.</summary>
    public string? Reason { get; private set; }

    public Guid? SupersededById { get; private set; }

    /// <summary>The Contract whose move-in or move-out a handover reading records.</summary>
    public Guid? ContractId { get; private set; }

    /// <summary>
    /// A move-in or move-out reading of a Contract. It stands for the start of its day, so a
    /// move-out and a move-in on the same Meter and day share one value.
    /// </summary>
    public static MeterReading RecordHandover(
        Guid meterId,
        Guid contractId,
        bool moveIn,
        DateOnly date,
        long value,
        MeterReading? previous,
        MeterReading? next,
        DateOnly today
    )
    {
        if (contractId == Guid.Empty)
        {
            throw new ArgumentException(
                "A handover reading needs its Contract.",
                nameof(contractId)
            );
        }
        var reading = Create(
            meterId,
            moveIn ? ReadingContext.MoveIn : ReadingContext.MoveOut,
            date,
            value,
            previous,
            next,
            today,
            null,
            null
        );
        reading.ContractId = contractId;
        return reading;
    }

    /// <summary>
    /// Checks a value against its official neighbours on the same Meter: not in the future, not
    /// before or below the previous one, not after or above the next one. Equal is allowed.
    /// </summary>
    public static bool IsValidNext(
        DateOnly date,
        long value,
        MeterReading? previous,
        DateOnly today,
        MeterReading? next = null
    ) =>
        value >= 0
        && date <= today
        && (previous is null || (date >= previous.ReadingDate && value >= previous.Value))
        && (next is null || (date <= next.ReadingDate && value <= next.Value));

    internal static MeterReading Record(
        Guid meterId,
        ReadingContext context,
        DateOnly date,
        long value,
        MeterReading? previous,
        DateOnly today
    ) => Create(meterId, context, date, value, previous, null, today, null, null);

    /// <summary>The reading that closes a period for a Meter.</summary>
    public static MeterReading RecordPeriodic(
        Guid meterId,
        BillingPeriod period,
        DateOnly date,
        long value,
        MeterReading? previous,
        MeterReading? next,
        DateOnly today
    )
    {
        ArgumentNullException.ThrowIfNull(period);
        if (period.Status != BillingPeriodStatus.Open || !period.AcceptsPeriodicDate(date))
        {
            throw new ArgumentException(
                "A periodic reading belongs to an open period and its window.",
                nameof(date)
            );
        }
        return Create(
            meterId,
            ReadingContext.Periodic,
            date,
            value,
            previous,
            next,
            today,
            period.Id,
            null
        );
    }

    /// <summary>
    /// Replaces this official reading with a new one of the same Meter, context and period. This
    /// reading stays, superseded, so the history is kept.
    /// </summary>
    public MeterReading Correct(
        DateOnly date,
        long value,
        string reason,
        MeterReading? previous,
        MeterReading? next,
        DateOnly today
    )
    {
        if (Status != ReadingStatus.Official)
        {
            throw new InvalidOperationException("Only an official reading is corrected.");
        }
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new ArgumentException("A correction needs a reason.", nameof(reason));
        }
        var correction = Create(
            MeterId,
            Context,
            date,
            value,
            previous,
            next,
            today,
            BillingPeriodId,
            reason.Trim()
        );
        correction.ContractId = ContractId;
        Status = ReadingStatus.Superseded;
        SupersededById = correction.Id;
        return correction;
    }

    private static MeterReading Create(
        Guid meterId,
        ReadingContext context,
        DateOnly date,
        long value,
        MeterReading? previous,
        MeterReading? next,
        DateOnly today,
        Guid? billingPeriodId,
        string? reason
    )
    {
        if (
            (previous is not null && previous.MeterId != meterId)
            || (next is not null && next.MeterId != meterId)
        )
        {
            throw new ArgumentException("A neighbouring reading belongs to another Meter.");
        }
        if (!IsValidNext(date, value, previous, today, next))
        {
            throw new ArgumentException(
                "A reading is not in the future and stays between its neighbours.",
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
            BillingPeriodId = billingPeriodId,
            Reason = reason,
        };
    }
}
