namespace BHMS_Backend.Domain.Payments;

public enum PaymentMethod
{
    Cash,
    BankTransfer,
}

public static class PaymentValues
{
    public static IReadOnlyList<string> Methods { get; } = ["cash", "bank_transfer"];

    public static string ToCanonicalValue(this PaymentMethod value) => Methods[(int)value];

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
