using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Properties;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Domain.UnitTests.Contracts;

public sealed class ContractDepositTests
{
    private static readonly DateOnly s_today = new(2026, 11, 22);
    private static readonly DateTimeOffset s_now = new(2026, 11, 22, 3, 0, 0, TimeSpan.Zero);

    private static ContractDeposit Record(
        long amount = 3_000_000,
        DateOnly? on = null,
        string method = DepositMethod.Cash,
        string? reference = null
    ) => ContractDeposit.Record(Guid.NewGuid(), amount, on ?? s_today, s_today, method, reference);

    [Test]
    public void RecordShouldStartCollectedAndTrimTheReference()
    {
        var deposit = Record(method: DepositMethod.BankTransfer, reference: "  FT26-001  ");

        deposit.Status.ShouldBe(DepositStatus.Collected);
        deposit.Amount.ShouldBe(3_000_000);
        deposit.Reference.ShouldBe("FT26-001");
        deposit.VoidReason.ShouldBeNull();
    }

    [Test]
    public void CashMayHaveAReceiptNumberOrNone()
    {
        Record(reference: null).Reference.ShouldBeNull();
        Record(reference: "   ").Reference.ShouldBeNull();
        Record(reference: "PT-9").Reference.ShouldBe("PT-9");
    }

    [Test]
    public void ABankTransferShouldNeedItsReference()
    {
        Should.Throw<ArgumentException>(() => Record(method: DepositMethod.BankTransfer));
        Should.Throw<ArgumentException>(() =>
            Record(method: DepositMethod.BankTransfer, reference: "  ")
        );
    }

    [Test]
    public void RecordShouldRejectZeroNegativeFutureAndUnknownValues()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => Record(amount: 0));
        Should.Throw<ArgumentException>(() => Record(amount: -5));
        Should.Throw<ArgumentException>(() => Record(on: s_today.AddDays(1)));
        Should.Throw<ArgumentException>(() => Record(method: "card"));
        Should.Throw<ArgumentException>(() => Record(reference: new string('x', 201)));
        Record(on: s_today.AddDays(-400)).CollectedOn.ShouldBe(s_today.AddDays(-400));
    }

    [Test]
    public void VoidShouldKeepTheRecordWithItsReasonAndOnlyWorkOnce()
    {
        var deposit = Record();
        var actor = Guid.NewGuid();

        deposit
            .Void(" Nhập sai số tiền ", actor, s_now)
            .ShouldBe(LifecycleTransitionOutcome.Succeeded);

        deposit.Status.ShouldBe(DepositStatus.Voided);
        deposit.VoidReason.ShouldBe("Nhập sai số tiền");
        deposit.VoidedBy.ShouldBe(actor);
        deposit.VoidedAt.ShouldBe(s_now);
        deposit.Amount.ShouldBe(3_000_000);
        deposit
            .Void("Lần nữa", actor, s_now)
            .ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
    }

    [TestCase("")]
    [TestCase("   ")]
    public void VoidShouldRequireAReason(string reason) =>
        Should.Throw<ArgumentException>(() => Record().Void(reason, Guid.NewGuid(), s_now));

    [Test]
    public void StatusValuesShouldRoundTrip()
    {
        foreach (var status in Enum.GetValues<DepositStatus>())
        {
            DepositStatusExtensions.FromCanonicalValue(status.ToCanonicalValue()).ShouldBe(status);
        }
        Should.Throw<ArgumentException>(() => DepositStatusExtensions.FromCanonicalValue("paid"));
    }
}
