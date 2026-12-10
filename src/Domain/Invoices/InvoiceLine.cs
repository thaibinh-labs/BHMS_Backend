namespace BHMS_Backend.Domain.Invoices;

/// <summary>How a generated line reached its amount; kept with the line.</summary>
public sealed record InvoiceLineBreakdown(int ChargeableDays, int DaysInMonth, int OccupantDays);

/// <summary>
/// One amount on an invoice. A generated line names its source and keeps its inputs, so the
/// invoice stays explainable after prices or Contracts change.
/// </summary>
public sealed class InvoiceLine : BaseEntity
{
    public const int DescriptionMaxLength = 200;
    public const int ReasonMaxLength = 500;
    public const int LabelMaxLength = 200;

    private InvoiceLine() { }

    public Guid InvoiceId { get; private set; }
    public int SortOrder { get; internal set; }
    public InvoiceLineKind Kind { get; private set; }

    /// <summary>The first day of the month the amount belongs to.</summary>
    public DateOnly Month { get; private set; }

    public Guid? ServiceId { get; private set; }
    public Guid? SeriesId { get; private set; }
    public Guid? PolicyVersionId { get; private set; }
    public Guid? FinalizedChargeId { get; private set; }

    /// <summary>The service name when the line was made.</summary>
    public string? Label { get; private set; }

    public string? Method { get; private set; }
    public string? Description { get; private set; }
    public string? Reason { get; private set; }
    public long Quantity { get; private set; }
    public long? UnitAmount { get; private set; }

    /// <summary>Signed: a discount is negative.</summary>
    public long Amount { get; private set; }

    /// <summary>The <see cref="InvoiceLineBreakdown"/> as JSON; empty for manual lines.</summary>
    public string? Breakdown { get; private set; }

    public string? SourceKey { get; private set; }

    /// <summary>True while the invoice is a draft or issued; a cancelled invoice frees its sources.</summary>
    public bool IsSourceActive { get; internal set; }

    public static string RentKey(Guid contractId, DateOnly month) =>
        $"rent:{contractId:N}:{InvoiceValues.MonthCode(month)}";

    public static string PrepaidKey(Guid contractId, Guid serviceId, DateOnly month) =>
        $"prepaid:{contractId:N}:{serviceId:N}:{InvoiceValues.MonthCode(month)}";

    public static string ChargeKey(Guid finalizedChargeId) => $"charge:{finalizedChargeId:N}";

    public static InvoiceLine Rent(
        Guid contractId,
        DateOnly month,
        long monthlyRent,
        long amount,
        string breakdown
    ) =>
        new()
        {
            Kind = InvoiceLineKind.Rent,
            Month = month,
            Quantity = 1,
            UnitAmount = monthlyRent,
            Amount = amount,
            Breakdown = breakdown,
            SourceKey = RentKey(contractId, month),
            IsSourceActive = true,
        };

    public static InvoiceLine Prepaid(
        Guid contractId,
        DateOnly month,
        Guid serviceId,
        Guid seriesId,
        Guid policyVersionId,
        string label,
        string method,
        long quantity,
        long unitAmount,
        long amount,
        string breakdown
    ) =>
        new()
        {
            Kind = InvoiceLineKind.PrepaidService,
            Month = month,
            ServiceId = serviceId,
            SeriesId = seriesId,
            PolicyVersionId = policyVersionId,
            Label = label,
            Method = method,
            Quantity = quantity,
            UnitAmount = unitAmount,
            Amount = amount,
            Breakdown = breakdown,
            SourceKey = PrepaidKey(contractId, serviceId, month),
            IsSourceActive = true,
        };

    public static InvoiceLine Arrears(FinalizedChargeSource charge, string label) =>
        new()
        {
            Kind = InvoiceLineKind.ArrearsService,
            Month = charge.Month,
            ServiceId = charge.ServiceId,
            SeriesId = charge.SeriesId,
            PolicyVersionId = charge.PolicyVersionId,
            FinalizedChargeId = charge.Id,
            Label = label,
            Method = charge.Method,
            Quantity = charge.Quantity,
            UnitAmount = charge.UnitAmount,
            Amount = charge.Amount,
            Breakdown = charge.Breakdown,
            SourceKey = ChargeKey(charge.Id),
            IsSourceActive = true,
        };

    /// <summary>A charge or a discount typed in by the user; the amount is given positive.</summary>
    public static InvoiceLine Manual(
        InvoiceLineKind kind,
        DateOnly month,
        string description,
        long amount,
        string reason
    )
    {
        if (!kind.IsManual())
        {
            throw new ArgumentException("Not a manual line.", nameof(kind));
        }
        if (!TextRules.IsRequired(description, DescriptionMaxLength))
        {
            throw new ArgumentException("A description is required.", nameof(description));
        }
        if (!TextRules.IsRequired(reason, ReasonMaxLength, allowNewlines: true))
        {
            throw new ArgumentException("A reason is required.", nameof(reason));
        }
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(amount, 0);
        return new InvoiceLine
        {
            Kind = kind,
            Month = month,
            Description = description.Trim(),
            Reason = reason.Trim(),
            Quantity = 1,
            UnitAmount = amount,
            Amount = kind == InvoiceLineKind.ManualDiscount ? -amount : amount,
            IsSourceActive = true,
        };
    }
}

/// <summary>What an arrears line copies from a finalized charge.</summary>
public sealed record FinalizedChargeSource(
    Guid Id,
    DateOnly Month,
    Guid ServiceId,
    Guid SeriesId,
    Guid PolicyVersionId,
    string Method,
    long Quantity,
    long? UnitAmount,
    long Amount,
    string Breakdown
);
