using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Properties;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Domain.UnitTests.Contracts;

public sealed class ContractTests
{
    private static readonly DateTimeOffset s_now = new(2026, 11, 22, 3, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly s_start = new(2026, 12, 1);

    [Test]
    public void CreationShouldStartADraftWithTheGeneratedCodeAndOnePrimaryHolder()
    {
        var holder = Guid.NewGuid();
        var contract = Create(holder);
        contract.Status.ShouldBe(ContractStatus.Draft);
        contract.Code.ShouldBe("HD-TRO01-0007");
        contract.CodeSequence.ShouldBe(7);
        contract.PrimaryHolder!.TenantId.ShouldBe(holder);
        contract.Members.Count.ShouldBe(1);
        contract.Terms.RentAmount.ShouldBe(3_000_000);
    }

    [Test]
    public void CodeShouldPadTheSequenceToFourDigitsAndGrowPastThem()
    {
        Contract.FormatCode("TRO01", 1).ShouldBe("HD-TRO01-0001");
        Contract.FormatCode("TRO01", 12345).ShouldBe("HD-TRO01-12345");
    }

    [Test]
    public void PlannedEndMayEqualButNotPrecedeTheStart()
    {
        Contract.IsValidDates(s_start, s_start).ShouldBeTrue();
        Contract.IsValidDates(s_start, null).ShouldBeTrue();
        Contract.IsValidDates(s_start, s_start.AddDays(-1)).ShouldBeFalse();
        Should.Throw<ArgumentException>(() => Create(plannedEnd: s_start.AddDays(-1)));
    }

    [TestCase(0)]
    [TestCase(32)]
    public void BillingDayShouldStayBetweenOneAndThirtyOne(int day) =>
        Should.Throw<ArgumentOutOfRangeException>(() => Terms(billingDay: day));

    [TestCase(1)]
    [TestCase(31)]
    public void BillingDayShouldAcceptTheBounds(int day) =>
        Terms(billingDay: day).BillingDay.ShouldBe(day);

    [Test]
    public void TermsShouldRejectNegativeMoneyAndUnknownBasis()
    {
        Should.Throw<ArgumentException>(() => Terms(rent: -1));
        Should.Throw<ArgumentException>(() => Terms(deposit: -1));
        Should.Throw<ArgumentException>(() => Terms(basis: "someday"));
    }

    [Test]
    public void TermsShouldListWhatASubmitStillNeeds()
    {
        var empty = Terms(billingDay: null, basis: null, deposit: null);
        empty
            .MissingForSubmit()
            .ShouldBe(["BillingDay", "ChargeStartBasis", "AgreedDepositAmount"]);
        Terms().MissingForSubmit().ShouldBeEmpty();
        // A zero deposit is a decision, not a gap.
        Terms(deposit: 0).MissingForSubmit().ShouldBeEmpty();
    }

    [Test]
    public void SubmitAndReviseShouldMoveBetweenDraftAndPendingOnly()
    {
        var contract = Create();
        contract.Revise(s_now).ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
        contract.Submit(s_now).ShouldBe(LifecycleTransitionOutcome.Succeeded);
        contract.Status.ShouldBe(ContractStatus.PendingSignature);
        contract.Submit(s_now).ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
        contract
            .UpdateDraft(Guid.NewGuid(), s_start, null, Terms(), s_now)
            .ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
        contract.Revise(s_now).ShouldBe(LifecycleTransitionOutcome.Succeeded);
        contract.Status.ShouldBe(ContractStatus.Draft);
    }

    [Test]
    public void SubmitShouldRefuseIncompleteTerms()
    {
        var contract = Create(terms: Terms(billingDay: null));
        Should.Throw<InvalidOperationException>(() => contract.Submit(s_now));
    }

    [Test]
    public void UpdateShouldReplaceTheDraftTermsAndKeepTheCode()
    {
        var contract = Create();
        var room = Guid.NewGuid();
        contract
            .UpdateDraft(
                room,
                s_start.AddDays(3),
                s_start.AddDays(400),
                Terms(rent: 4_000_000),
                s_now
            )
            .ShouldBe(LifecycleTransitionOutcome.Succeeded);
        contract.RoomId.ShouldBe(room);
        contract.StartDate.ShouldBe(s_start.AddDays(3));
        contract.Terms.RentAmount.ShouldBe(4_000_000);
        contract.Code.ShouldBe("HD-TRO01-0007");
    }

    [Test]
    public void StatusValuesShouldRoundTrip()
    {
        foreach (var status in Enum.GetValues<ContractStatus>())
        {
            ContractStatusExtensions.FromCanonicalValue(status.ToCanonicalValue()).ShouldBe(status);
        }
        ContractStatusExtensions.TryFromCanonicalValue("open", out _).ShouldBeFalse();
    }

    private static ContractTerms Terms(
        long rent = 3_000_000,
        int? billingDay = 5,
        string? basis = ChargeStartBasis.ContractStart,
        long? deposit = 3_000_000
    ) => ContractTerms.Create(rent, billingDay, basis, deposit, "  Terms  ", null);

    private static Contract Create(
        Guid? holder = null,
        DateOnly? plannedEnd = null,
        ContractTerms? terms = null
    ) =>
        Contract.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "TRO01",
            7,
            s_start,
            plannedEnd,
            terms ?? Terms(),
            holder ?? Guid.NewGuid(),
            s_now
        );
}
