namespace BHMS_Backend.Domain.Invoices;

public enum InvoiceStatus
{
    Draft,
    Issued,
    Cancelled,
}

public enum InvoiceLineKind
{
    Rent,
    PrepaidService,
    ArrearsService,
    ManualCharge,
    ManualDiscount,
}

public static class InvoiceValues
{
    public static IReadOnlyList<string> Statuses { get; } = ["draft", "issued", "cancelled"];

    public static IReadOnlyList<string> LineKinds { get; } =
    ["rent", "prepaid_service", "arrears_service", "manual_charge", "manual_discount"];

    public static string ToCanonicalValue(this InvoiceStatus value) => Statuses[(int)value];

    public static string ToCanonicalValue(this InvoiceLineKind value) => LineKinds[(int)value];

    public static bool IsManual(this InvoiceLineKind value) =>
        value is InvoiceLineKind.ManualCharge or InvoiceLineKind.ManualDiscount;

    public static InvoiceStatus ParseStatus(string value) =>
        Statuses.ToList().IndexOf(value) is var index and >= 0
            ? (InvoiceStatus)index
            : throw new ArgumentException("Unknown invoice status.", nameof(value));

    public static InvoiceLineKind ParseLineKind(string value) =>
        TryParseLineKind(value, out var kind)
            ? kind
            : throw new ArgumentException("Unknown invoice line kind.", nameof(value));

    public static bool TryParseLineKind(string? value, out InvoiceLineKind kind)
    {
        var index = value is null ? -1 : LineKinds.ToList().IndexOf(value);
        kind = index < 0 ? default : (InvoiceLineKind)index;
        return index >= 0;
    }

    /// <summary>The first day of a month, written <c>YYYY-MM</c>.</summary>
    public static string MonthCode(DateOnly month) => $"{month.Year:0000}-{month.Month:00}";

    public static DateOnly FirstOfMonth(DateOnly date) => new(date.Year, date.Month, 1);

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

    /// <summary>
    /// The next occurrence of the billing day on or after a date, using the last day of a
    /// month that has no such day.
    /// </summary>
    public static DateOnly NextBillingDay(DateOnly from, int billingDay)
    {
        var inMonth = new DateOnly(
            from.Year,
            from.Month,
            Math.Min(billingDay, DateTime.DaysInMonth(from.Year, from.Month))
        );
        if (inMonth >= from)
        {
            return inMonth;
        }
        var next = from.AddMonths(1);
        return new DateOnly(
            next.Year,
            next.Month,
            Math.Min(billingDay, DateTime.DaysInMonth(next.Year, next.Month))
        );
    }
}
