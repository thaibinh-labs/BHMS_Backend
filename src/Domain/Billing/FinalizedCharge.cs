namespace BHMS_Backend.Domain.Billing;

/// <summary>
/// An arrears charge that is final: never edited or deleted, and the only source invoicing
/// reads (REQ-CHARGE-006). It keeps the version and the breakdown it was computed from.
/// </summary>
public sealed class FinalizedCharge : BaseAuditableEntity
{
    private FinalizedCharge() { }

    public Guid PropertyId { get; private set; }
    public Guid BillingPeriodId { get; private set; }

    /// <summary>The first day of the period's month, so locks can compare months.</summary>
    public DateOnly PeriodMonth { get; private set; }

    public Guid ContractId { get; private set; }
    public Guid ServiceId { get; private set; }
    public Guid SeriesId { get; private set; }
    public Guid PolicyVersionId { get; private set; }
    public CalculationMethod Method { get; private set; }
    public long Quantity { get; private set; }
    public long? UnitPrice { get; private set; }
    public long? FixedAmount { get; private set; }
    public long Amount { get; private set; }

    /// <summary>The calculation breakdown as JSON: days, segments and explanation.</summary>
    public string Breakdown { get; private set; } = string.Empty;

    public static FinalizedCharge From(BillingPeriod period, ChargeLine line, string breakdown)
    {
        ArgumentNullException.ThrowIfNull(period);
        ArgumentNullException.ThrowIfNull(line);
        ArgumentException.ThrowIfNullOrWhiteSpace(breakdown);
        return new FinalizedCharge
        {
            PropertyId = period.PropertyId,
            BillingPeriodId = period.Id,
            PeriodMonth = new DateOnly(period.StartDate.Year, period.StartDate.Month, 1),
            ContractId = line.ContractId,
            ServiceId = line.ServiceId,
            SeriesId = line.SeriesId,
            PolicyVersionId = line.VersionId,
            Method = line.Method,
            Quantity = line.Quantity,
            UnitPrice = line.UnitPrice,
            FixedAmount = line.FixedAmount,
            Amount = line.Amount,
            Breakdown = breakdown,
        };
    }
}

/// <summary>
/// Marks that a Contract's charges for a period are final, even when it has none, so a later
/// period finalization does not compute them again.
/// </summary>
public sealed class ContractChargeFinalization : BaseAuditableEntity
{
    private ContractChargeFinalization() { }

    public Guid PropertyId { get; private set; }
    public Guid BillingPeriodId { get; private set; }
    public DateOnly PeriodMonth { get; private set; }
    public Guid ContractId { get; private set; }

    public static ContractChargeFinalization For(BillingPeriod period, Guid contractId) =>
        new()
        {
            PropertyId = period.PropertyId,
            BillingPeriodId = period.Id,
            PeriodMonth = new DateOnly(period.StartDate.Year, period.StartDate.Month, 1),
            ContractId = contractId,
        };
}
