using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Occupancies;
using BHMS_Backend.Domain.Properties;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Domain.UnitTests.Contracts;

public sealed class ContractActivationTests
{
    private static readonly DateTimeOffset s_now = new(2026, 12, 10, 3, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly s_today = new(2026, 12, 10);
    private static readonly DateOnly s_start = new(2026, 12, 1);

    private static Contract Pending(int occupants = 2)
    {
        var holder = Guid.NewGuid();
        var contract = Contract.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "TRO01",
            1,
            s_start,
            null,
            ContractTerms.Create(1, 5, ChargeStartBasis.ContractStart, 0, null, null),
            holder,
            s_now
        );
        var plan = Enumerable
            .Range(0, occupants)
            .Select(_ => new PlannedOccupant(Guid.NewGuid()))
            .ToList();
        contract.ReplaceParticipants(holder, [], plan, s_now, out _);
        contract.Submit(s_now);
        return contract;
    }

    [Test]
    public void ActivationWithoutMoveInShouldKeepTheStaysPlannedAndRecordTheSignature()
    {
        var contract = Pending();
        var actor = Guid.NewGuid();

        contract
            .Activate(s_start.AddDays(2), actor, null, s_today, s_now)
            .ShouldBe(LifecycleTransitionOutcome.Succeeded);

        contract.Status.ShouldBe(ContractStatus.Active);
        contract.SignedOn.ShouldBe(s_start.AddDays(2));
        contract.SignedBy.ShouldBe(actor);
        contract.SignedAt.ShouldBe(s_now);
        contract.Occupancies.ShouldAllBe(stay => stay.Status == OccupancyStatus.Planned);
    }

    [Test]
    public void ActivationWithMoveInShouldStartEveryStayOnThatDay()
    {
        var contract = Pending(3);
        var movedIn = s_start.AddDays(5);

        contract.Activate(s_start, Guid.NewGuid(), movedIn, s_today, s_now);

        contract.Occupancies.ShouldAllBe(stay =>
            stay.Status == OccupancyStatus.Active
            && stay.StartDate == movedIn
            && stay.EndDate == null
        );
    }

    [Test]
    public void MoveInMayHappenTodayAndOnTheStartDate()
    {
        Pending().Activate(s_start, Guid.NewGuid(), s_today, s_today, s_now);
        Pending().Activate(s_start, Guid.NewGuid(), s_start, s_today, s_now);
    }

    [Test]
    public void ActivationShouldRejectBadDates()
    {
        // The signed date is not in the future, nor before the start; neither is the move-in.
        Should.Throw<ArgumentException>(() =>
            Pending().Activate(s_today.AddDays(1), Guid.NewGuid(), null, s_today, s_now)
        );
        Should.Throw<ArgumentException>(() =>
            Pending().Activate(s_start.AddDays(-1), Guid.NewGuid(), null, s_today, s_now)
        );
        Should.Throw<ArgumentException>(() =>
            Pending().Activate(s_start, Guid.NewGuid(), s_today.AddDays(1), s_today, s_now)
        );
        Should.Throw<ArgumentException>(() =>
            Pending().Activate(s_start, Guid.NewGuid(), s_start.AddDays(-1), s_today, s_now)
        );
    }

    [Test]
    public void ActivationShouldNeedAnOccupantAndAPendingContract()
    {
        Should.Throw<InvalidOperationException>(() =>
            Pending(occupants: 0).Activate(s_start, Guid.NewGuid(), null, s_today, s_now)
        );
        var draft = Contract.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "TRO01",
            1,
            s_start,
            null,
            ContractTerms.Create(1, 5, ChargeStartBasis.ContractStart, 0, null, null),
            Guid.NewGuid(),
            s_now
        );
        draft
            .Activate(s_start, Guid.NewGuid(), null, s_today, s_now)
            .ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
        var active = Pending();
        active.Activate(s_start, Guid.NewGuid(), null, s_today, s_now);
        active
            .Activate(s_start, Guid.NewGuid(), null, s_today, s_now)
            .ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
    }

    [Test]
    public void ConfirmMoveInShouldStartAllPlannedStaysOnceAndOnlyWhenActive()
    {
        var contract = Pending();
        contract
            .ConfirmMoveIn(s_start, s_today, s_now)
            .ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
        contract.Activate(s_start, Guid.NewGuid(), null, s_today, s_now);

        contract
            .ConfirmMoveIn(s_start.AddDays(3), s_today, s_now)
            .ShouldBe(LifecycleTransitionOutcome.Succeeded);

        contract.Occupancies.ShouldAllBe(stay =>
            stay.Status == OccupancyStatus.Active && stay.StartDate == s_start.AddDays(3)
        );
        contract
            .ConfirmMoveIn(s_start.AddDays(4), s_today, s_now)
            .ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
        Should.Throw<ArgumentException>(() =>
            Pending().ConfirmMoveIn(s_today.AddDays(1), s_today, s_now)
        );
    }

    [Test]
    public void ARoomShouldGoThroughMoveInOnlyFromAvailable()
    {
        static Room Create(RoomStatus status = RoomStatus.Available) =>
            Room.Create(
                Guid.NewGuid(),
                null,
                null,
                "R1",
                "Studio",
                null,
                Money.Create(1),
                2,
                status
            );

        var pending = Create();
        pending.BeginMoveIn().ShouldBe(LifecycleTransitionOutcome.Succeeded);
        pending.Status.ShouldBe(RoomStatus.PendingMoveIn);
        pending.BeginMoveIn().ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
        pending.ConfirmOccupied().ShouldBe(LifecycleTransitionOutcome.Succeeded);
        pending.Status.ShouldBe(RoomStatus.Occupied);

        var direct = Create();
        direct.ConfirmOccupied().ShouldBe(LifecycleTransitionOutcome.Succeeded);
        direct.Status.ShouldBe(RoomStatus.Occupied);
        direct.ConfirmOccupied().ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);

        var inactive = Create(RoomStatus.Inactive);
        inactive.BeginMoveIn().ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
        inactive.ConfirmOccupied().ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
    }

    [Test]
    public void AHeldDepositShouldNeverBeVoidedOrHeldTwice()
    {
        var deposit = ContractDeposit.Record(
            Guid.NewGuid(),
            100,
            s_today,
            s_today,
            DepositMethod.Cash,
            null
        );

        deposit.Hold(s_now).ShouldBe(LifecycleTransitionOutcome.Succeeded);

        deposit.Status.ShouldBe(DepositStatus.Held);
        deposit.Hold(s_now).ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
        deposit
            .Void("Nhầm", Guid.NewGuid(), s_now)
            .ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
    }
}
