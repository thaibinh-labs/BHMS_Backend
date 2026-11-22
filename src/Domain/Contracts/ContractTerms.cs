using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Domain.Contracts;

/// <summary>
/// The commercial terms of a Contract, owned by it and independent of the Room price after
/// creation. Billing day, basis and agreed deposit may stay empty in a draft; submit needs them.
/// </summary>
public sealed class ContractTerms
{
    public const int MinimumBillingDay = 1;
    public const int MaximumBillingDay = 31;
    public const int TextTermsMaxLength = 10_000;
    public const int NoteMaxLength = 2_000;

    private ContractTerms() { }

    public long RentAmount { get; private set; }
    public int? BillingDay { get; private set; }
    public string? ChargeStartBasis { get; private set; }
    public long? AgreedDepositAmount { get; private set; }
    public string? TextTerms { get; private set; }
    public string? Note { get; private set; }

    public static ContractTerms Create(
        long rentAmount,
        int? billingDay,
        string? chargeStartBasis,
        long? agreedDepositAmount,
        string? textTerms,
        string? note
    )
    {
        // Money checks the amount and the VND-only rule.
        _ = Money.Create(rentAmount);
        if (agreedDepositAmount is { } deposit)
        {
            _ = Money.Create(deposit);
        }
        if (!IsValidBillingDay(billingDay))
        {
            throw new ArgumentOutOfRangeException(nameof(billingDay));
        }
        if (chargeStartBasis is not null && !Contracts.ChargeStartBasis.IsValid(chargeStartBasis))
        {
            throw new ArgumentException("Unknown charge-start basis.", nameof(chargeStartBasis));
        }
        textTerms = Optional(textTerms);
        note = Optional(note);
        if (!TextRules.FitsAfterTrimming(textTerms, TextTermsMaxLength))
        {
            throw new ArgumentException("The terms text is too long.", nameof(textTerms));
        }
        if (!TextRules.FitsAfterTrimming(note, NoteMaxLength))
        {
            throw new ArgumentException("The note is too long.", nameof(note));
        }
        return new ContractTerms
        {
            RentAmount = rentAmount,
            BillingDay = billingDay,
            ChargeStartBasis = chargeStartBasis,
            AgreedDepositAmount = agreedDepositAmount,
            TextTerms = textTerms,
            Note = note,
        };
    }

    public static bool IsValidBillingDay(int? value) =>
        value is null or >= MinimumBillingDay and <= MaximumBillingDay;

    /// <summary>The names of the terms a submit still needs, in a stable order.</summary>
    public IReadOnlyList<string> MissingForSubmit()
    {
        var missing = new List<string>();
        if (BillingDay is null)
        {
            missing.Add(nameof(BillingDay));
        }
        if (ChargeStartBasis is null)
        {
            missing.Add(nameof(ChargeStartBasis));
        }
        if (AgreedDepositAmount is null)
        {
            missing.Add(nameof(AgreedDepositAmount));
        }
        return missing;
    }

    private static string? Optional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
