using BHMS_Backend.Domain.Invoices;
using BHMS_Backend.Domain.Payments;
using BHMS_Backend.Domain.Properties;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Domain.UnitTests.Payments;

public sealed class PaymentTests
{
    private static readonly DateOnly s_today = new(2026, 12, 4);
    private static readonly DateTimeOffset s_now = new(2026, 12, 4, 3, 0, 0, TimeSpan.Zero);

    private static Payment Record(
        long amount = 1_000_000,
        DateOnly? date = null,
        PaymentMethod method = PaymentMethod.Cash,
        string? reference = null
    ) =>
        Payment.Record(
            Guid.NewGuid(),
            null,
            "P1",
            7,
            amount,
            date ?? s_today,
            s_today,
            method,
            reference,
            null,
            null,
            s_now
        );

    [Test]
    public void Record_builds_code_and_has_all_money_unallocated()
    {
        var payment = Record();

        payment.Code.ShouldBe("PAY-P1-0007");
        payment.Unallocated.ShouldBe(1_000_000);
    }

    [Test]
    public void Record_accepts_a_past_date_but_not_a_future_one()
    {
        Should.NotThrow(() => Record(date: s_today.AddDays(-30)));
        Should.Throw<ArgumentException>(() => Record(date: s_today.AddDays(1)));
    }

    [Test]
    public void Record_requires_a_reference_for_a_bank_transfer()
    {
        Should.Throw<ArgumentException>(() => Record(method: PaymentMethod.BankTransfer));
        Should.NotThrow(() => Record(method: PaymentMethod.BankTransfer, reference: "FT123"));
    }

    [TestCase(0)]
    [TestCase(-5)]
    public void Record_rejects_a_non_positive_amount(long amount) =>
        Should.Throw<ArgumentOutOfRangeException>(() => Record(amount));

    [Test]
    public void Allocate_reduces_the_unallocated_amount_and_never_exceeds_it()
    {
        var payment = Record(1_000_000);

        payment.Allocate(Guid.NewGuid(), 600_000, s_now);

        payment.Allocated.ShouldBe(600_000);
        payment.Unallocated.ShouldBe(400_000);
        Should.Throw<InvalidOperationException>(() =>
            payment.Allocate(Guid.NewGuid(), 400_001, s_now)
        );
    }

    [Test]
    public void CanTake_follows_the_unallocated_amount_and_refuses_a_voided_payment()
    {
        var payment = Record(1_000_000);
        payment.Allocate(Guid.NewGuid(), 600_000, s_now);

        payment.CanTake(400_000).ShouldBeTrue();
        payment.CanTake(400_001).ShouldBeFalse();
        payment.Void("Wrong", null, s_now, out _);
        payment.CanTake(1).ShouldBeFalse();
    }

    [Test]
    public void Settlement_is_derived_from_total_and_allocated()
    {
        InvoiceSettlement.StatusOf(100, 0).ShouldBe(SettlementStatus.Unpaid);
        InvoiceSettlement.StatusOf(100, 40).ShouldBe(SettlementStatus.PartiallyPaid);
        InvoiceSettlement.StatusOf(100, 100).ShouldBe(SettlementStatus.Paid);
        InvoiceSettlement.Outstanding(100, 40).ShouldBe(60);
        InvoiceSettlement.IsOverdue(60, s_today.AddDays(-1), s_today).ShouldBeTrue();
        InvoiceSettlement.IsOverdue(0, s_today.AddDays(-1), s_today).ShouldBeFalse();
        InvoiceSettlement.IsOverdue(60, s_today, s_today).ShouldBeFalse();
    }

    [Test]
    public void Reverse_allocation_adds_a_negative_row_and_frees_the_money_once()
    {
        var payment = Record(1_000_000);
        var allocation = payment.Allocate(Guid.NewGuid(), 600_000, s_now);

        payment
            .ReverseAllocation(allocation.Id, "Wrong invoice", s_now, out var reversal)
            .ShouldBe(LifecycleTransitionOutcome.Succeeded);

        reversal!.Amount.ShouldBe(-600_000);
        payment.Allocated.ShouldBe(0);
        payment.Unallocated.ShouldBe(1_000_000);
        payment
            .ReverseAllocation(allocation.Id, "Again", s_now, out _)
            .ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
    }

    [Test]
    public void Void_reverses_every_active_allocation_and_blocks_further_use()
    {
        var payment = Record(1_000_000);
        payment.Allocate(Guid.NewGuid(), 300_000, s_now);
        payment.Allocate(Guid.NewGuid(), 200_000, s_now);

        payment
            .Void("Typed twice", null, s_now, out var reversals)
            .ShouldBe(LifecycleTransitionOutcome.Succeeded);

        reversals.Count.ShouldBe(2);
        payment.Allocated.ShouldBe(0);
        payment.Unallocated.ShouldBe(0);
        Should.Throw<InvalidOperationException>(() => payment.Allocate(Guid.NewGuid(), 1, s_now));
        payment
            .Void("Again", null, s_now, out _)
            .ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
    }

    [Test]
    public void Refund_comes_out_of_the_unallocated_amount_and_blocks_a_void()
    {
        var payment = Record(1_000_000);
        payment.Allocate(Guid.NewGuid(), 700_000, s_now);

        payment.Refund(
            200_000,
            s_today,
            s_today,
            PaymentMethod.Cash,
            null,
            "Overpaid",
            null,
            s_now
        );

        payment.Unallocated.ShouldBe(100_000);
        Should.Throw<InvalidOperationException>(() =>
            payment.Refund(
                100_001,
                s_today,
                s_today,
                PaymentMethod.Cash,
                null,
                "Too much",
                null,
                s_now
            )
        );
        payment
            .Void("Wrong", null, s_now, out _)
            .ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
    }

    [TestCase(false, 0, PaymentStatus.Recorded)]
    [TestCase(false, 40, PaymentStatus.PartiallyRefunded)]
    [TestCase(false, 100, PaymentStatus.Refunded)]
    [TestCase(true, 0, PaymentStatus.Voided)]
    public void Status_is_derived_from_the_void_and_the_refunds(
        bool voided,
        long refunded,
        PaymentStatus expected
    ) => PaymentValues.StatusOf(voided, 100, refunded).ShouldBe(expected);
}
