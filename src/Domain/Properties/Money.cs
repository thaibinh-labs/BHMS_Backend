namespace BHMS_Backend.Domain.Properties;

/// <summary>A non-negative amount with an explicit currency; P1 accepts VND only.</summary>
public sealed class Money : ValueObject
{
    private Money()
    {
    }

    private Money(long amount, string currency)
    {
        Amount = amount;
        Currency = currency;
    }

    public long Amount { get; private set; }
    public string Currency { get; private set; } = "VND";

    public static Money Create(long amount, string currency = "VND")
    {
        if (amount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Amount cannot be negative.");
        }

        if (!string.Equals(currency?.Trim(), "VND", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Only VND is supported.", nameof(currency));
        }

        return new Money(amount, "VND");
    }

    protected override IEnumerable<object> GetEqualityComponents()
    {
        yield return Amount;
        yield return Currency;
    }
}
