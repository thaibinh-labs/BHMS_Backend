using BHMS_Backend.Domain.Constants;

namespace BHMS_Backend.Domain.Properties;

public sealed class Money : ValueObject
{
    private Money(long amount) => Amount = amount;

    public const long MinimumAmount = 0;

    public long Amount { get; }

    public static Money Create(long amount, string currency = CurrencyCodes.Vnd)
    {
        if (amount < MinimumAmount || currency != CurrencyCodes.Vnd)
        {
            throw new ArgumentException(
                "A non-negative VND amount is required.",
                amount < MinimumAmount ? nameof(amount) : nameof(currency)
            );
        }
        return new Money(amount);
    }

    protected override IEnumerable<object> GetEqualityComponents()
    {
        yield return Amount;
    }
}
