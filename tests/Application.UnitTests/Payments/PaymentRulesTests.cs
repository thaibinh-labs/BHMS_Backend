using BHMS_Backend.Application.Payments;
using BHMS_Backend.Domain.Payments;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Payments;

public sealed class PaymentRulesTests
{
    private static readonly DateOnly s_today = new(2026, 11, 20);

    [Test]
    public void A_future_date_is_refused()
    {
        PaymentRules
            .CheckDateAndReference(s_today.AddDays(1), s_today, PaymentMethod.Cash, null)
            .ShouldNotBeNull();
    }

    [Test]
    public void A_bank_transfer_needs_a_reference_but_cash_does_not()
    {
        PaymentRules
            .CheckDateAndReference(s_today, s_today, PaymentMethod.BankTransfer, " ")
            .ShouldNotBeNull();
        PaymentRules
            .CheckDateAndReference(s_today, s_today, PaymentMethod.Cash, null)
            .ShouldBeNull();
        PaymentRules
            .CheckDateAndReference(s_today, s_today, PaymentMethod.BankTransfer, "FT-1")
            .ShouldBeNull();
    }
}
