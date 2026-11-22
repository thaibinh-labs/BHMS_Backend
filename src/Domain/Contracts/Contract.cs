using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Domain.Contracts;

/// <summary>
/// One agreement to rent one Room, with its own lifecycle and terms. A draft or pending Contract
/// never reserves the Room (BR-CONTRACT-015); only activation moves the Room.
/// </summary>
public sealed class Contract : BaseAuditableEntity
{
    public const int CodeMaxLength = 64;

    private readonly List<ContractMember> _members = [];

    private Contract() { }

    public Guid PropertyId { get; private set; }
    public Guid RoomId { get; private set; }

    /// <summary>System-generated per Property, never edited, never reused.</summary>
    public string Code { get; private set; } = string.Empty;

    public int CodeSequence { get; private set; }
    public ContractStatus Status { get; private set; }
    public DateOnly StartDate { get; private set; }
    public DateOnly? PlannedEndDate { get; private set; }
    public ContractTerms Terms { get; private set; } = null!;
    public uint Version { get; private set; }
    public IReadOnlyCollection<ContractMember> Members => _members.AsReadOnly();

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

    /// <summary>Pending signature back to draft, to revise (BR-CONTRACT-011).</summary>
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

    /// <summary>A planned end may equal the start; it may not come before it (BR-CONTRACT-004).</summary>
    public static bool IsValidDates(DateOnly startDate, DateOnly? plannedEndDate) =>
        plannedEndDate is null || plannedEndDate >= startDate;

    private static void ValidateDates(DateOnly startDate, DateOnly? plannedEndDate)
    {
        if (!IsValidDates(startDate, plannedEndDate))
        {
            throw new ArgumentException(
                "The planned end date cannot be before the start date.",
                nameof(plannedEndDate)
            );
        }
    }
}
