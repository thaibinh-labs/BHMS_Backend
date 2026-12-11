using BHMS_Backend.Domain.Occupancies;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Domain.Contracts;

/// <summary>
/// One agreement to rent one Room, with its own lifecycle and terms. A draft or pending Contract
/// never reserves the Room; only activation moves the Room.
/// </summary>
public sealed class Contract : BaseAuditableEntity, IVersioned
{
    public const int CodeMaxLength = 64;

    private readonly List<ContractMember> _members = [];
    private readonly List<Occupancy> _occupancies = [];

    private Contract() { }

    public Guid PropertyId { get; private set; }
    public Guid RoomId { get; private set; }

    /// <summary>System-generated per Property, never edited, never reused.</summary>
    public string Code { get; private set; } = string.Empty;

    /// <summary>The code in upper case, computed by the database for case-blind search.</summary>
    public string NormalizedCode { get; private set; } = string.Empty;

    public int CodeSequence { get; private set; }
    public ContractStatus Status { get; private set; }
    public DateOnly StartDate { get; private set; }
    public DateOnly? PlannedEndDate { get; private set; }
    public ContractTerms Terms { get; private set; } = null!;

    /// <summary>The date the paper was signed, entered by the actor at activation.</summary>
    public DateOnly? SignedOn { get; private set; }

    public Guid? SignedBy { get; private set; }
    public DateTimeOffset? SignedAt { get; private set; }

    public string? CancelReason { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }
    public Guid? CancelledBy { get; private set; }

    /// <summary>The first day the Occupants are no longer there; set by administrative closure.</summary>
    public DateOnly? ActualEndDate { get; private set; }

    public string? ClosureReason { get; private set; }
    public DateTimeOffset? ClosedAt { get; private set; }
    public Guid? ClosedBy { get; private set; }
    public uint Version { get; private set; }
    public IReadOnlyCollection<ContractMember> Members => _members.AsReadOnly();
    public IReadOnlyCollection<Occupancy> Occupancies => _occupancies.AsReadOnly();

    public ContractMember? PrimaryHolder => _members.SingleOrDefault(member => member.IsPrimary);

    public static string FormatCode(string propertyCode, int sequence) =>
        $"HD-{propertyCode}-{sequence:0000}";

    /// <summary>Starts a draft with its primary holder. Money and dates are checked here.</summary>
    public static Contract Create(
        Guid propertyId,
        Guid roomId,
        string propertyCode,
        int codeSequence,
        DateOnly startDate,
        DateOnly? plannedEndDate,
        ContractTerms terms,
        Guid primaryHolderTenantId,
        DateTimeOffset now
    )
    {
        if (propertyId == Guid.Empty || roomId == Guid.Empty)
        {
            throw new ArgumentException("A Property and a Room are required.", nameof(roomId));
        }
        ArgumentOutOfRangeException.ThrowIfLessThan(codeSequence, 1);
        ArgumentException.ThrowIfNullOrWhiteSpace(propertyCode);
        ArgumentNullException.ThrowIfNull(terms);
        ValidateDates(startDate, plannedEndDate);
        var contract = new Contract
        {
            PropertyId = propertyId,
            RoomId = roomId,
            Code = FormatCode(propertyCode, codeSequence),
            CodeSequence = codeSequence,
            Status = ContractStatus.Draft,
            StartDate = startDate,
            PlannedEndDate = plannedEndDate,
            Terms = terms,
        };
        contract._members.Add(
            ContractMember.Create(
                contract.Id,
                primaryHolderTenantId,
                ContractMemberRole.PrimaryContractHolder
            )
        );
        contract.LastModified = now;
        return contract;
    }

    /// <summary>Full replace of the editable terms while the Contract is a draft.</summary>
    public LifecycleTransitionOutcome UpdateDraft(
        Guid roomId,
        DateOnly startDate,
        DateOnly? plannedEndDate,
        ContractTerms terms,
        DateTimeOffset now
    )
    {
        ArgumentNullException.ThrowIfNull(terms);
        if (roomId == Guid.Empty)
        {
            throw new ArgumentException("A Room is required.", nameof(roomId));
        }
        ValidateDates(startDate, plannedEndDate);
        if (Status != ContractStatus.Draft)
        {
            return LifecycleTransitionOutcome.InvalidCurrentState;
        }
        RoomId = roomId;
        StartDate = startDate;
        PlannedEndDate = plannedEndDate;
        Terms = terms;
        LastModified = now;
        return LifecycleTransitionOutcome.Succeeded;
    }

    /// <summary>
    /// Draft to pending signature. The caller has checked <see cref="ContractTerms.MissingForSubmit"/>.
    /// </summary>
    public LifecycleTransitionOutcome Submit(DateTimeOffset now)
    {
        if (Status != ContractStatus.Draft)
        {
            return LifecycleTransitionOutcome.InvalidCurrentState;
        }
        if (Terms.MissingForSubmit().Count > 0)
        {
            throw new InvalidOperationException("The terms are incomplete.");
        }
        Status = ContractStatus.PendingSignature;
        LastModified = now;
        return LifecycleTransitionOutcome.Succeeded;
    }

    /// <summary>Pending signature back to draft, to revise.</summary>
    public LifecycleTransitionOutcome Revise(DateTimeOffset now)
    {
        if (Status != ContractStatus.PendingSignature)
        {
            return LifecycleTransitionOutcome.InvalidCurrentState;
        }
        Status = ContractStatus.Draft;
        LastModified = now;
        return LifecycleTransitionOutcome.Succeeded;
    }

    /// <summary>
    /// Replaces the member list and the plan of initial Occupants while the Contract is a draft.
    /// Members and Occupants that stay keep their rows. The caller adds and removes the rows named
    /// in <paramref name="changes"/> in the context. Eligibility, capacity and overlap are the
    /// caller's checks, because they need other aggregates.
    /// </summary>
    public LifecycleTransitionOutcome ReplaceParticipants(
        Guid primaryHolderTenantId,
        IReadOnlyCollection<Guid> coTenantIds,
        IReadOnlyCollection<PlannedOccupant> occupants,
        DateTimeOffset now,
        out ParticipantChanges changes
    )
    {
        ArgumentNullException.ThrowIfNull(coTenantIds);
        ArgumentNullException.ThrowIfNull(occupants);
        var wanted = new Dictionary<Guid, string>
        {
            [primaryHolderTenantId] = ContractMemberRole.PrimaryContractHolder,
        };
        foreach (var tenantId in coTenantIds)
        {
            if (!wanted.TryAdd(tenantId, ContractMemberRole.CoTenant))
            {
                throw new ArgumentException(
                    "A Tenant appears once in the members.",
                    nameof(coTenantIds)
                );
            }
        }
        if (wanted.ContainsKey(Guid.Empty))
        {
            throw new ArgumentException("A Tenant is required.", nameof(coTenantIds));
        }
        var plan = new Dictionary<Guid, DateOnly>();
        foreach (var occupant in occupants)
        {
            var start = occupant.PlannedStartDate ?? StartDate;
            if (occupant.TenantId == Guid.Empty || !plan.TryAdd(occupant.TenantId, start))
            {
                throw new ArgumentException(
                    "A Tenant appears once in the Occupants.",
                    nameof(occupants)
                );
            }
            if (start < StartDate)
            {
                throw new ArgumentException(
                    "A stay cannot start before the Contract start date.",
                    nameof(occupants)
                );
            }
        }
        changes = ParticipantChanges.None;
        if (Status != ContractStatus.Draft)
        {
            return LifecycleTransitionOutcome.InvalidCurrentState;
        }

        var removedMembers = _members
            .Where(member => !wanted.ContainsKey(member.TenantId))
            .ToList();
        var removedOccupancies = _occupancies
            .Where(occupancy => !plan.ContainsKey(occupancy.TenantId))
            .ToList();
        var changed = removedMembers.Count > 0 || removedOccupancies.Count > 0;
        _members.RemoveAll(removedMembers.Contains);
        _occupancies.RemoveAll(removedOccupancies.Contains);
        foreach (var member in _members.Where(member => member.Role != wanted[member.TenantId]))
        {
            member.ChangeRole(wanted[member.TenantId]);
            changed = true;
        }
        var addedMembers = wanted
            .Where(entry => _members.All(member => member.TenantId != entry.Key))
            .Select(entry => ContractMember.Create(Id, entry.Key, entry.Value))
            .ToList();
        _members.AddRange(addedMembers);
        foreach (
            var occupancy in _occupancies.Where(occupancy =>
                occupancy.StartDate != plan[occupancy.TenantId]
            )
        )
        {
            occupancy.Replan(plan[occupancy.TenantId]);
            changed = true;
        }
        var addedOccupancies = plan.Where(entry =>
                _occupancies.All(occupancy => occupancy.TenantId != entry.Key)
            )
            .Select(entry => Occupancy.Plan(Id, entry.Key, entry.Value))
            .ToList();
        _occupancies.AddRange(addedOccupancies);
        changed |= addedMembers.Count > 0 || addedOccupancies.Count > 0;
        if (changed)
        {
            LastModified = now;
        }
        changes = new ParticipantChanges(
            changed,
            addedMembers,
            removedMembers,
            addedOccupancies,
            removedOccupancies
        );
        return LifecycleTransitionOutcome.Succeeded;
    }

    /// <summary>
    /// Files may be added, replaced or removed while the Contract is a draft, pending or active
    /// Contract; an ended or cancelled Contract is read-only.
    /// </summary>
    public bool AllowsFileChanges =>
        Status is ContractStatus.Draft or ContractStatus.PendingSignature or ContractStatus.Active;

    /// <summary>
    /// Pending signature to active, with the signed confirmation. With a move-in date every
    /// planned stay begins that day too; without one the stays stay planned. The caller has checked
    /// the Room, the deposit and the participants, and moves the Room and the deposit itself.
    /// </summary>
    public LifecycleTransitionOutcome Activate(
        DateOnly signedOn,
        Guid actorId,
        DateOnly? movedInOn,
        DateOnly today,
        DateTimeOffset now
    )
    {
        if (!DateRules.IsBetween(signedOn, StartDate, today))
        {
            throw new ArgumentException(
                "The signed date is not after today and not before the start date.",
                nameof(signedOn)
            );
        }
        ValidateMoveIn(movedInOn, today);
        if (Status != ContractStatus.PendingSignature)
        {
            return LifecycleTransitionOutcome.InvalidCurrentState;
        }
        if (_occupancies.Count == 0)
        {
            throw new InvalidOperationException("An Occupant is needed to activate.");
        }
        Status = ContractStatus.Active;
        SignedOn = signedOn;
        SignedBy = actorId;
        SignedAt = now;
        LastModified = now;
        if (movedInOn is { } day)
        {
            BeginStays(day);
        }
        return LifecycleTransitionOutcome.Succeeded;
    }

    /// <summary>
    /// The move-in of an active Contract whose Occupants had not arrived: one act for all of
    /// them, from one actual date.
    /// </summary>
    public LifecycleTransitionOutcome ConfirmMoveIn(
        DateOnly movedInOn,
        DateOnly today,
        DateTimeOffset now
    )
    {
        ValidateMoveIn(movedInOn, today);
        if (
            Status != ContractStatus.Active
            || !_occupancies.Any(occupancy => occupancy.Status == OccupancyStatus.Planned)
        )
        {
            return LifecycleTransitionOutcome.InvalidCurrentState;
        }
        BeginStays(movedInOn);
        LastModified = now;
        return LifecycleTransitionOutcome.Succeeded;
    }

    public const int ReasonMaxLength = 500;

    /// <summary>Closure frees the Room for renting, or takes it out of renting.</summary>
    public static bool IsValidRoomTarget(string? value) =>
        RoomStatusExtensions.TryFromCanonicalValue(value, out var target)
        && target is RoomStatus.Available or RoomStatus.Inactive;

    public static bool IsValidReason(string? reason) =>
        TextRules.IsRequired(reason, ReasonMaxLength);

    /// <summary>
    /// Cancels a draft or pending Contract with a reason. Its planned stays are
    /// cancelled with it. The caller has checked that no deposit stands; the Room is not touched.
    /// </summary>
    public LifecycleTransitionOutcome Cancel(string reason, Guid actorId, DateTimeOffset now)
    {
        if (!IsValidReason(reason))
        {
            throw new ArgumentException("A meaningful reason is required.", nameof(reason));
        }
        if (Status is not (ContractStatus.Draft or ContractStatus.PendingSignature))
        {
            return LifecycleTransitionOutcome.InvalidCurrentState;
        }
        foreach (var occupancy in _occupancies.Where(o => o.Status == OccupancyStatus.Planned))
        {
            occupancy.CancelStay();
        }
        Status = ContractStatus.Cancelled;
        CancelReason = reason.Trim();
        CancelledAt = now;
        CancelledBy = actorId;
        LastModified = now;
        return LifecycleTransitionOutcome.Succeeded;
    }

    /// <summary>
    /// The latest day a stay began: the actual end date may not come before it.
    /// Null when nobody moved in.
    /// </summary>
    public DateOnly? LatestMoveIn =>
        _occupancies
            .Where(occupancy => occupancy.Status == OccupancyStatus.Active)
            .Select(occupancy => (DateOnly?)occupancy.StartDate)
            .Max();

    /// <summary>
    /// Administrative closure of an active Contract: active stays end on the
    /// actual end date, stays that never began are cancelled, and the Contract is ended. The caller
    /// moves the Room and leaves the deposit held.
    /// </summary>
    public LifecycleTransitionOutcome Close(
        DateOnly actualEndDate,
        string reason,
        Guid actorId,
        DateOnly today,
        DateTimeOffset now
    )
    {
        if (!IsValidReason(reason))
        {
            throw new ArgumentException("A meaningful reason is required.", nameof(reason));
        }
        if (
            !DateRules.IsBetween(actualEndDate, StartDate, today)
            || !DateRules.IsNotBefore(actualEndDate, LatestMoveIn)
        )
        {
            throw new ArgumentException(
                "The end date is not after today and not before the start date or the move-in.",
                nameof(actualEndDate)
            );
        }
        if (Status != ContractStatus.Active)
        {
            return LifecycleTransitionOutcome.InvalidCurrentState;
        }
        foreach (var occupancy in _occupancies)
        {
            if (occupancy.Status is OccupancyStatus.Active or OccupancyStatus.Planned)
            {
                occupancy.EndStay(actualEndDate);
            }
        }
        Status = ContractStatus.Ended;
        ActualEndDate = actualEndDate;
        ClosureReason = reason.Trim();
        ClosedAt = now;
        ClosedBy = actorId;
        LastModified = now;
        return LifecycleTransitionOutcome.Succeeded;
    }

    private void BeginStays(DateOnly movedInOn)
    {
        foreach (var occupancy in _occupancies.Where(o => o.Status == OccupancyStatus.Planned))
        {
            occupancy.BeginStay(movedInOn);
        }
    }

    /// <summary>The actual move-in is not in the future and not before the Contract start.</summary>
    private void ValidateMoveIn(DateOnly? movedInOn, DateOnly today)
    {
        if (movedInOn is { } day && !DateRules.IsBetween(day, StartDate, today))
        {
            throw new ArgumentException(
                "The move-in date is not after today and not before the start date.",
                nameof(movedInOn)
            );
        }
    }

    private static void ValidateDates(DateOnly startDate, DateOnly? plannedEndDate)
    {
        if (!DateRules.IsNotBefore(plannedEndDate, startDate))
        {
            throw new ArgumentException(
                "The planned end date cannot be before the start date.",
                nameof(plannedEndDate)
            );
        }
    }
}

/// <summary>One initial Occupant. A missing start means the Contract start date.</summary>
public sealed record PlannedOccupant(Guid TenantId, DateOnly? PlannedStartDate = null);

/// <summary>What a participant replace did, so the caller can add and remove the rows.</summary>
public sealed record ParticipantChanges(
    bool Changed,
    IReadOnlyList<ContractMember> AddedMembers,
    IReadOnlyList<ContractMember> RemovedMembers,
    IReadOnlyList<Occupancy> AddedOccupancies,
    IReadOnlyList<Occupancy> RemovedOccupancies
)
{
    public static ParticipantChanges None { get; } = new(false, [], [], [], []);
}
