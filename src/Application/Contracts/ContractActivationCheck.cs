using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Contracts;

/// <summary>What stops a pending Contract from being activated, as stable codes (REQ-CONTRACT-009).</summary>
public static class ActivationBlockers
{
    public const string RoomNotAvailable = "room_not_available";
    public const string DepositRequired = "deposit_required";
    public const string NoOccupants = "no_occupants";
    public const string ParticipantNotEligible = "participant_not_eligible";
    public const string CapacityExceeded = "capacity_exceeded";
    public const string StayOverlap = "stay_overlap";
}

/// <summary>
/// The single list of activation preconditions. Activation fails on the first blocker, and the
/// Contract detail shows all of them, so the screen and the rule never disagree.
/// </summary>
internal static class ContractActivationCheck
{
    internal sealed record Blocker(string Code, ApplicationError Error);

    // liveDeposit is the deposit that is not voided, if any; a missing movedInOn keeps each planned start.
    internal static async Task<IReadOnlyList<Blocker>> EvaluateAsync(
        IApplicationDbContext context,
        Contract contract,
        Room room,
        ContractDeposit? liveDeposit,
        DateOnly? movedInOn,
        CancellationToken token
    )
    {
        var blockers = new List<Blocker>();
        // Only a Room that is available can be taken; a Room another Contract holds is not.
        if (room.Status != RoomStatus.Available)
        {
            blockers.Add(
                new(ActivationBlockers.RoomNotAvailable, ContractErrors.RoomNotAvailable())
            );
        }
        if (
            contract.Terms.AgreedDepositAmount is > 0 and var agreed
            && (
                liveDeposit is not { Status: DepositStatus.Collected }
                || liveDeposit.Amount != agreed
            )
        )
        {
            blockers.Add(new(ActivationBlockers.DepositRequired, ContractErrors.DepositRequired()));
        }
        var occupants = contract.Occupancies.ToList();
        if (occupants.Count == 0)
        {
            blockers.Add(new(ActivationBlockers.NoOccupants, ContractErrors.NoOccupants()));
            return blockers;
        }
        var holder = contract.PrimaryHolder!.TenantId;
        var eligibility = await ContractParticipantRules.CheckEligibilityAsync(
            context,
            contract.PropertyId,
            holder,
            contract
                .Members.Where(member => !member.IsPrimary)
                .Select(member => member.TenantId)
                .ToList(),
            occupants.Select(occupancy => occupancy.TenantId).ToList(),
            token
        );
        if (eligibility.IsFailure)
        {
            blockers.Add(new(ActivationBlockers.ParticipantNotEligible, eligibility.Error));
        }
        if (occupants.Count > room.Capacity)
        {
            blockers.Add(
                new(
                    ActivationBlockers.CapacityExceeded,
                    ContractErrors.CapacityExceeded(room.Capacity)
                )
            );
        }
        var overlap = await ContractParticipantRules.CheckOverlapAsync(
            context,
            contract.PropertyId,
            contract.Id,
            occupants
                .Select(occupancy => new ContractParticipantRules.Stay(
                    occupancy.TenantId,
                    movedInOn ?? occupancy.StartDate
                ))
                .ToList(),
            token
        );
        if (overlap.IsFailure)
        {
            blockers.Add(new(ActivationBlockers.StayOverlap, overlap.Error));
        }
        return blockers;
    }
}
