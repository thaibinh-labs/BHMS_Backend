namespace BHMS_Backend.Domain.Payments;

public enum PaymentMethod
{
    Cash,
    BankTransfer,
}

/// <summary>Where a payment stands, derived from its void and refunds, never stored.</summary>
public enum PaymentStatus
{
    Recorded,
    PartiallyRefunded,
    Refunded,
    Voided,
}

public static class PaymentValues
{
    public static IReadOnlyList<string> Methods { get; } = ["cash", "bank_transfer"];

    public static IReadOnlyList<string> Statuses { get; } =
    ["recorded", "partially_refunded", "refunded", "voided"];

    public static string ToCanonicalValue(this PaymentMethod value) => Methods[(int)value];

    public static string ToCanonicalValue(this PaymentStatus value) => Statuses[(int)value];

    public static PaymentStatus StatusOf(bool voided, long amount, long refunded) =>
        voided ? PaymentStatus.Voided
        : refunded <= 0 ? PaymentStatus.Recorded
        : refunded >= amount ? PaymentStatus.Refunded
        : PaymentStatus.PartiallyRefunded;

    public static PaymentMethod ParseMethod(string value) =>
        TryParseMethod(value, out var method)
            ? method
            : throw new ArgumentException("Unknown payment method.", nameof(value));

    public static bool TryParseMethod(string? value, out PaymentMethod method)
    {
        var index = value is null ? -1 : Methods.ToList().IndexOf(value);
        method = index < 0 ? default : (PaymentMethod)index;
        return index >= 0;
    }
}
