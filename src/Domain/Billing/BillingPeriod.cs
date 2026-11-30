using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Domain.Billing;

public enum BillingPeriodStatus
{
    Open,
    Finalized,
}

public static class BillingPeriodStatusValues
{
    public const string Open = "open";
    public const string Finalized = "finalized";

    public static IReadOnlyList<string> All { get; } = [Open, Finalized];

    public static string ToCanonicalValue(this BillingPeriodStatus status) =>
        status switch
        {
            BillingPeriodStatus.Open => Open,
            BillingPeriodStatus.Finalized => Finalized,
            _ => throw new ArgumentOutOfRangeException(nameof(status)),
        };

    public static BillingPeriodStatus Parse(string value) =>
        value switch
        {
            Open => BillingPeriodStatus.Open,
            Finalized => BillingPeriodStatus.Finalized,
            _ => throw new ArgumentException("Unknown billing period status.", nameof(value)),
        };
}

/// <summary>
/// One calendar month of a Property, coded <c>YYYY-MM</c>. Only the first period may start
/// mid-month; each next one starts the day after the previous end, so periods never overlap or
/// leave a gap.
/// </summary>
public sealed class BillingPeriod : BaseAuditableEntity, IVersioned
{
    public const int CodeLength = 7;

    /// <summary>A periodic reading may be taken this many days before or after the period end.</summary>
    public const int ReadingWindowDays = 5;

    private BillingPeriod() { }

    public Guid PropertyId { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public DateOnly StartDate { get; private set; }
    public DateOnly EndDate { get; private set; }
    public BillingPeriodStatus Status { get; private set; }
    public uint Version { get; private set; }

    public DateOnly ReadingWindowStart => EndDate.AddDays(-ReadingWindowDays);
    public DateOnly ReadingWindowEnd => EndDate.AddDays(ReadingWindowDays);

    public static string CodeOf(DateOnly date) => $"{date.Year:0000}-{date.Month:00}";

    /// <summary>The first period of a Property starts on any day that has arrived.</summary>
    public static BillingPeriod OpenFirst(Guid propertyId, DateOnly startDate, DateOnly today)
    {
        if (propertyId == Guid.Empty)
        {
            throw new ArgumentException("A Property is required.", nameof(propertyId));
        }
        if (startDate > today)
        {
            throw new ArgumentException("A period opens once its start has arrived.");
        }
        return New(propertyId, startDate);
    }

    /// <summary>The period of the next month, once its first day has arrived.</summary>
    public BillingPeriod OpenNext(DateOnly today)
    {
        var start = EndDate.AddDays(1);
        if (start > today)
        {
            throw new InvalidOperationException("The next period opens on its first day.");
        }
        return New(PropertyId, start);
    }

    /// <summary>Whether the period is over, so it may be finalized (DEC-092).</summary>
    public bool HasEnded(DateOnly today) => today > EndDate;

    /// <summary>Locks the period once every charge is final; it never reopens.</summary>
    public LifecycleTransitionOutcome Finalize(DateOnly today)
    {
        if (Status != BillingPeriodStatus.Open || !HasEnded(today))
        {
            return LifecycleTransitionOutcome.InvalidCurrentState;
        }
        Status = BillingPeriodStatus.Finalized;
        return LifecycleTransitionOutcome.Succeeded;
    }

    public bool AcceptsPeriodicDate(DateOnly date) =>
        date >= ReadingWindowStart && date <= ReadingWindowEnd;

    /// <summary>Whether a day of a stay falls inside the period.</summary>
    public bool Overlaps(DateOnly stayStart, DateOnly? stayEnd) =>
        stayStart <= EndDate && (stayEnd is null || stayEnd > StartDate);

    private static BillingPeriod New(Guid propertyId, DateOnly start) =>
        new()
        {
            PropertyId = propertyId,
            Code = CodeOf(start),
            StartDate = start,
            EndDate = new DateOnly(start.Year, start.Month, 1).AddMonths(1).AddDays(-1),
            Status = BillingPeriodStatus.Open,
        };
}
