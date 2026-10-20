namespace BHMS_Backend.Domain.Properties;

public sealed class Money : ValueObject
{
    private Money(long amount) => Amount = amount;

    public long Amount { get; }

    public static Money Create(long amount, string currency = "VND")
    {
        if (amount < 0 || currency != "VND")
        {
            throw new ArgumentException("A non-negative VND amount is required.");
        }
        return new Money(amount);
    }

    protected override IEnumerable<object> GetEqualityComponents()
    {
        yield return Amount;
    }
}
