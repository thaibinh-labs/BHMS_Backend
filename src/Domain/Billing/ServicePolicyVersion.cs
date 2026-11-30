using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Domain.Billing;

/// <summary>
/// The price of a series from a start month on, with no end: a period uses the active version
/// with the latest start not after it. Draft and active versions stay editable until a finalized
/// charge or an issued prepaid line uses them (DEC-088); an active unused one can be cancelled.
/// </summary>
public sealed class ServicePolicyVersion : BaseAuditableEntity, IVersioned
{
    public const int NoteMaxLength = 500;

    private ServicePolicyVersion() { }

    public Guid PropertyId { get; private set; }
    public Guid SeriesId { get; private set; }

    /// <summary>The first day of the month the version starts in.</summary>
    public DateOnly StartMonth { get; private set; }

    public CalculationMethod Method { get; private set; }

    /// <summary>VND per unit, for metered and quantity methods.</summary>
    public long? UnitPrice { get; private set; }

    /// <summary>VND per month, for fixed methods.</summary>
    public long? FixedAmount { get; private set; }

    public string? Note { get; private set; }
    public PolicyVersionStatus Status { get; private set; }
    public uint Version { get; private set; }

    public static string MonthCode(DateOnly month) => $"{month.Year:0000}-{month.Month:00}";

    /// <summary>Reads <c>YYYY-MM</c> as the first day of that month.</summary>
    public static bool TryParseMonth(string? value, out DateOnly month)
    {
        month = default;
        return value is { Length: 7 }
            && value[4] == '-'
            && int.TryParse(value.AsSpan(0, 4), out var year)
            && int.TryParse(value.AsSpan(5, 2), out var number)
            && year is >= 2000 and <= 9999
            && number is >= 1 and <= 12
            && (month = new DateOnly(year, number, 1)) != default;
    }

    public static bool IsValidNote(string? value) =>
        TextRules.IsOptional(value, NoteMaxLength, allowNewlines: true);

    /// <summary>A price fits the method: a unit price, a fixed amount or none, never negative.</summary>
    public static bool IsValidPrice(CalculationMethod method, long? unitPrice, long? fixedAmount) =>
        (method.UsesUnitPrice() ? unitPrice is >= 0 : unitPrice is null)
        && (method.UsesFixedAmount() ? fixedAmount is >= 0 : fixedAmount is null);

    /// <summary>Whether a series of this service and timing may use the method.</summary>
    public static bool Fits(
        ServiceCategory category,
        ChargeTiming timing,
        CalculationMethod method
    ) => category.Allows(method) && timing.Allows(method);

    public static ServicePolicyVersion Create(
        ServicePolicySeries series,
        ServiceCategory category,
        DateOnly startMonth,
        CalculationMethod method,
        long? unitPrice,
        long? fixedAmount,
        string? note
    )
    {
        ArgumentNullException.ThrowIfNull(series);
        var version = new ServicePolicyVersion
        {
            PropertyId = series.PropertyId,
            SeriesId = series.Id,
            Status = PolicyVersionStatus.Draft,
        };
        version.Set(series, category, startMonth, method, unitPrice, fixedAmount, note);
        return version;
    }

    public void Update(
        ServicePolicySeries series,
        ServiceCategory category,
        DateOnly startMonth,
        CalculationMethod method,
        long? unitPrice,
        long? fixedAmount,
        string? note
    )
    {
        if (Status == PolicyVersionStatus.Cancelled)
        {
            throw new InvalidOperationException("A cancelled version does not change.");
        }
        Set(series, category, startMonth, method, unitPrice, fixedAmount, note);
    }

    public LifecycleTransitionOutcome Publish()
    {
        if (Status != PolicyVersionStatus.Draft)
        {
            return LifecycleTransitionOutcome.InvalidCurrentState;
        }
        Status = PolicyVersionStatus.Active;
        return LifecycleTransitionOutcome.Succeeded;
    }

    public LifecycleTransitionOutcome Cancel()
    {
        if (Status != PolicyVersionStatus.Active)
        {
            return LifecycleTransitionOutcome.InvalidCurrentState;
        }
        Status = PolicyVersionStatus.Cancelled;
        return LifecycleTransitionOutcome.Succeeded;
    }

    private void Set(
        ServicePolicySeries series,
        ServiceCategory category,
        DateOnly startMonth,
        CalculationMethod method,
        long? unitPrice,
        long? fixedAmount,
        string? note
    )
    {
        if (series.Id != SeriesId)
        {
            throw new ArgumentException("The version belongs to another series.", nameof(series));
        }
        if (startMonth.Day != 1)
        {
            throw new ArgumentException("A version starts on a month.", nameof(startMonth));
        }
        if (!Fits(category, series.Timing, method))
        {
            throw new ArgumentException("The method does not fit the service.", nameof(method));
        }
        if (!IsValidPrice(method, unitPrice, fixedAmount))
        {
            throw new ArgumentException("The price does not fit the method.", nameof(unitPrice));
        }
        if (!IsValidNote(note))
        {
            throw new ArgumentException("A valid note is required.", nameof(note));
        }
        StartMonth = startMonth;
        Method = method;
        UnitPrice = unitPrice;
        FixedAmount = fixedAmount;
        Note = TextRules.Optional(note);
    }
}
