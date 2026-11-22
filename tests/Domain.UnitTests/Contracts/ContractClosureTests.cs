using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Occupancies;
using BHMS_Backend.Domain.Properties;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Domain.UnitTests.Contracts;

public sealed class ContractClosureTests
{
    private static readonly DateTimeOffset s_now = new(2027, 3, 10, 3, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly s_today = new(2027, 3, 10);
    private static readonly DateOnly s_start = new(2026, 12, 1);

    private static Contract Active(DateOnly? movedInOn)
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
        contract.ReplaceParticipants(
            holder,
            [],
            [new PlannedOccupant(holder), new PlannedOccupant(Guid.NewGuid())],
            s_now,
            out _
        );
        contract.Submit(s_now);
        contract.Activate(s_start, Guid.NewGuid(), movedInOn, s_today, s_now);
        return contract;
    }

    private static Contract Draft()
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
        contract.ReplaceParticipants(holder, [], [new PlannedOccupant(holder)], s_now, out _);
        return contract;
    }

    [Test]
    public void CancelShouldKeepTheContractWithItsReasonAndCancelThePlannedStays()
    {
        var contract = Draft();
        var actor = Guid.NewGuid();

        contract
            .Cancel(" Khách đổi ý ", actor, s_now)
            .ShouldBe(LifecycleTransitionOutcome.Succeeded);

        contract.Status.ShouldBe(ContractStatus.Cancelled);
        contract.CancelReason.ShouldBe("Khách đổi ý");
        contract.CancelledBy.ShouldBe(actor);
        contract.CancelledAt.ShouldBe(s_now);
        contract.Occupancies.ShouldAllBe(stay => stay.Status == OccupancyStatus.Cancelled);
    }

    [Test]
    public void CancelShouldWorkOnAPendingContractAndRefuseAnythingElse()
    {
        var pending = Draft();
        pending.Submit(s_now);
        pending
            .Cancel("Nhầm", Guid.NewGuid(), s_now)
            .ShouldBe(LifecycleTransitionOutcome.Succeeded);
        pending
            .Cancel("Lại", Guid.NewGuid(), s_now)
            .ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
        Active(null)
            .Cancel("Không được", Guid.NewGuid(), s_now)
            .ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
        Should.Throw<ArgumentException>(() => Draft().Cancel("  ", Guid.NewGuid(), s_now));
    }

    [Test]
    public void ClosureShouldEndActiveStaysOnTheEndDateAndFreezeTheContract()
    {
        var contract = Active(s_start.AddDays(2));
        var end = s_start.AddDays(60);

        contract
            .Close(end, "Hết thuê", Guid.NewGuid(), s_today, s_now)
            .ShouldBe(LifecycleTransitionOutcome.Succeeded);

        contract.Status.ShouldBe(ContractStatus.Ended);
        contract.ActualEndDate.ShouldBe(end);
        contract.ClosureReason.ShouldBe("Hết thuê");
        contract.Occupancies.ShouldAllBe(stay =>
            stay.Status == OccupancyStatus.Ended
            && stay.EndDate == end
            && stay.StartDate == s_start.AddDays(2)
        );
    }

    [Test]
    public void ClosingAContractNobodyMovedIntoShouldCancelTheStaysAndMakeNoFakeOne()
    {
        // AC-MG03-008.
        var contract = Active(null);

        contract.Close(s_start, "Không dọn vào", Guid.NewGuid(), s_today, s_now);

        contract.Status.ShouldBe(ContractStatus.Ended);
        contract.Occupancies.ShouldAllBe(stay => stay.Status == OccupancyStatus.Cancelled);
        contract.Occupancies.ShouldAllBe(stay => stay.EndDate == null);
        contract.LatestMoveIn.ShouldBeNull();
    }

    [Test]
    public void AZeroLengthStayIsValidWhenTheEndEqualsTheMoveIn()
    {
        var contract = Active(s_start.AddDays(5));

        contract.Close(s_start.AddDays(5), "Đi ngay", Guid.NewGuid(), s_today, s_now);

        contract.Occupancies.ShouldAllBe(stay =>
            stay.Status == OccupancyStatus.Ended && stay.StartDate == stay.EndDate
        );
        Occupancy.Overlaps(s_start.AddDays(5), s_start.AddDays(5), s_start, null).ShouldBeFalse();
    }

    [Test]
    public void ClosureShouldRejectAnEndDateInTheFutureBeforeTheStartOrBeforeTheMoveIn()
    {
        var movedIn = s_start.AddDays(10);

        Should.Throw<ArgumentException>(() =>
            Active(movedIn).Close(s_today.AddDays(1), "x", Guid.NewGuid(), s_today, s_now)
        );
        Should.Throw<ArgumentException>(() =>
            Active(movedIn).Close(s_start.AddDays(-1), "x", Guid.NewGuid(), s_today, s_now)
        );
        Should.Throw<ArgumentException>(() =>
            Active(movedIn).Close(movedIn.AddDays(-1), "x", Guid.NewGuid(), s_today, s_now)
        );
        // Today and the move-in day itself are valid ends.
        Active(movedIn).Close(s_today, "x", Guid.NewGuid(), s_today, s_now);
        Active(movedIn).Close(movedIn, "x", Guid.NewGuid(), s_today, s_now);
    }

    [Test]
    public void ClosureShouldNeedAReasonAndAnActiveContract()
    {
        Should.Throw<ArgumentException>(() =>
            Active(null).Close(s_start, " ", Guid.NewGuid(), s_today, s_now)
        );
        var pending = Draft();
        pending.Submit(s_now);
        pending
            .Close(s_start, "Lý do", Guid.NewGuid(), s_today, s_now)
            .ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
        var ended = Active(null);
        ended.Close(s_start, "Xong", Guid.NewGuid(), s_today, s_now);
        ended
            .Close(s_start, "Lại", Guid.NewGuid(), s_today, s_now)
            .ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
    }

    [Test]
    public void ARoomShouldBeReleasedFromAContractOrDeactivatedOnlyFromOccupied()
    {
        static Room Make(RoomStatus status) =>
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

        var waiting = Make(RoomStatus.Available);
        waiting.BeginMoveIn();
        waiting.ReleaseAfterContract().ShouldBe(LifecycleTransitionOutcome.Succeeded);
        waiting.Status.ShouldBe(RoomStatus.Available);
        waiting.BeginMoveIn();
        waiting.ReleaseAndStopRenting().ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);

        var occupied = Make(RoomStatus.Available);
        occupied.ConfirmOccupied();
        occupied.ReleaseAndStopRenting().ShouldBe(LifecycleTransitionOutcome.Succeeded);
        occupied.Status.ShouldBe(RoomStatus.Inactive);

        var back = Make(RoomStatus.Available);
        back.ConfirmOccupied();
        back.ReleaseAfterContract().ShouldBe(LifecycleTransitionOutcome.Succeeded);
        back.Status.ShouldBe(RoomStatus.Available);
        Make(RoomStatus.Available)
            .ReleaseAfterContract()
            .ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
        Make(RoomStatus.Inactive)
            .ReleaseAfterContract()
            .ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
    }
}
