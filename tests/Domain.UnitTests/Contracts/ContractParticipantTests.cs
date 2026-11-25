using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Occupancies;
using BHMS_Backend.Domain.Properties;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Domain.UnitTests.Contracts;

public sealed class ContractParticipantTests
{
    private static readonly DateTimeOffset s_now = new(2026, 11, 22, 3, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly s_start = new(2026, 12, 1);

    private static Contract Create(Guid holder) =>
        Contract.Create(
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

    [Test]
    public void ReplaceShouldAddMembersAndPlanOccupantsWithTheContractStartAsDefault()
    {
        var holder = Guid.NewGuid();
        var roommate = Guid.NewGuid();
        var contract = Create(holder);

        var outcome = contract.ReplaceParticipants(
            holder,
            [roommate],
            [new PlannedOccupant(holder), new PlannedOccupant(roommate, s_start.AddDays(3))],
            s_now,
            out var changes
        );

        outcome.ShouldBe(LifecycleTransitionOutcome.Succeeded);
        changes.Changed.ShouldBeTrue();
        changes.AddedMembers.Select(member => member.TenantId).ShouldBe([roommate]);
        changes.AddedOccupancies.Count.ShouldBe(2);
        contract.Members.Count.ShouldBe(2);
        contract.PrimaryHolder!.TenantId.ShouldBe(holder);
        contract
            .Occupancies.Single(occupancy => occupancy.TenantId == holder)
            .StartDate.ShouldBe(s_start);
        contract
            .Occupancies.Single(occupancy => occupancy.TenantId == roommate)
            .StartDate.ShouldBe(s_start.AddDays(3));
        contract.Occupancies.ShouldAllBe(occupancy => occupancy.Status == OccupancyStatus.Planned);
    }

    [Test]
    public void ReplaceShouldKeepRowsThatStayAndNameTheOnesThatLeave()
    {
        var holder = Guid.NewGuid();
        var roommate = Guid.NewGuid();
        var contract = Create(holder);
        contract.ReplaceParticipants(
            holder,
            [roommate],
            [new PlannedOccupant(holder), new PlannedOccupant(roommate)],
            s_now,
            out _
        );
        var holderRow = contract.Members.Single(member => member.TenantId == holder);

        contract.ReplaceParticipants(
            holder,
            [],
            [new PlannedOccupant(holder)],
            s_now,
            out var changes
        );

        changes.Changed.ShouldBeTrue();
        changes.RemovedMembers.Select(member => member.TenantId).ShouldBe([roommate]);
        changes.RemovedOccupancies.Select(occupancy => occupancy.TenantId).ShouldBe([roommate]);
        changes.AddedMembers.ShouldBeEmpty();
        contract.Members.Single().ShouldBeSameAs(holderRow);
    }

    [Test]
    public void ReplaceShouldMoveThePrimaryRoleWithoutDuplicatingRows()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var contract = Create(first);
        contract.ReplaceParticipants(first, [second], [], s_now, out _);

        contract.ReplaceParticipants(second, [first], [], s_now, out var changes);

        changes.Changed.ShouldBeTrue();
        changes.AddedMembers.ShouldBeEmpty();
        changes.RemovedMembers.ShouldBeEmpty();
        contract.PrimaryHolder!.TenantId.ShouldBe(second);
        contract.Members.Count.ShouldBe(2);
        contract.Members.Count(member => member.IsPrimary).ShouldBe(1);
    }

    [Test]
    public void ReplaceWithTheSameValuesShouldReportNoChange()
    {
        var holder = Guid.NewGuid();
        var contract = Create(holder);
        contract.ReplaceParticipants(holder, [], [new PlannedOccupant(holder)], s_now, out _);

        contract.ReplaceParticipants(
            holder,
            [],
            [new PlannedOccupant(holder)],
            s_now.AddDays(1),
            out var changes
        );

        changes.Changed.ShouldBeFalse();
        contract.LastModified.ShouldBe(s_now);
    }

    [Test]
    public void ReplaceShouldRejectDuplicatesAndEarlyStarts()
    {
        var holder = Guid.NewGuid();
        var other = Guid.NewGuid();
        var contract = Create(holder);

        Should.Throw<ArgumentException>(() =>
            contract.ReplaceParticipants(holder, [holder], [], s_now, out _)
        );
        Should.Throw<ArgumentException>(() =>
            contract.ReplaceParticipants(holder, [other, other], [], s_now, out _)
        );
        Should.Throw<ArgumentException>(() =>
            contract.ReplaceParticipants(
                holder,
                [],
                [new PlannedOccupant(other), new PlannedOccupant(other)],
                s_now,
                out _
            )
        );
        Should.Throw<ArgumentException>(() =>
            contract.ReplaceParticipants(
                holder,
                [],
                [new PlannedOccupant(other, s_start.AddDays(-1))],
                s_now,
                out _
            )
        );
        Should.Throw<ArgumentException>(() =>
            contract.ReplaceParticipants(Guid.Empty, [], [], s_now, out _)
        );
    }

    [Test]
    public void ReplaceShouldBeRefusedOutsideADraft()
    {
        var holder = Guid.NewGuid();
        var contract = Create(holder);
        contract.Submit(s_now);

        contract
            .ReplaceParticipants(holder, [], [], s_now, out var changes)
            .ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
        changes.Changed.ShouldBeFalse();
    }
}
