using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Domain.Invoices;

/// <summary>What a draft copies from the Contract, its Room and its primary holder.</summary>
public sealed record InvoiceSnapshot(
    string ContractCode,
    string RoomCode,
    Guid RecipientTenantId,
    string RecipientName,
    string? RecipientPhone,
    string? RecipientEmail,
    int? BillingDay
);

/// <summary>
/// The base invoice of one Contract for one calendar month. A draft is edited and may be
/// cancelled; issuing fixes its lines, code and dates for good.
/// </summary>
public sealed class Invoice : BaseAuditableEntity, IVersioned
{
    public const int NoteMaxLength = 1000;
    public const int CancelReasonMaxLength = 500;

    private readonly List<InvoiceLine> _lines = [];

    private Invoice() { }

    public Guid PropertyId { get; private set; }
    public Guid ContractId { get; private set; }
    public Guid RoomId { get; private set; }

    /// <summary>The first day of the month the invoice is for.</summary>
    public DateOnly Month { get; private set; }

    /// <summary>System-generated at issue, per Property, never reused; null while a draft.</summary>
    public string? Code { get; private set; }

    /// <summary>The codes below in upper case, computed by the database for case-blind search.</summary>
    public string? NormalizedCode { get; private set; }

    public int? CodeSequence { get; private set; }
    public InvoiceStatus Status { get; private set; }
    public DateOnly? IssueDate { get; private set; }
    public DateOnly DueDate { get; private set; }
    public string? Note { get; private set; }

    public string ContractCode { get; private set; } = string.Empty;
    public string RoomCode { get; private set; } = string.Empty;
    public string NormalizedContractCode { get; private set; } = string.Empty;
    public string NormalizedRoomCode { get; private set; } = string.Empty;
    public Guid RecipientTenantId { get; private set; }
    public string RecipientName { get; private set; } = string.Empty;
    public string? RecipientPhone { get; private set; }
    public string? RecipientEmail { get; private set; }
    public int? BillingDay { get; private set; }

    /// <summary>The total when issued; null while a draft.</summary>
    public long? OriginalTotal { get; private set; }

    /// <summary>The one invoice that closes a Contract after it ended, not a month's invoice.</summary>
    public bool IsSettlement { get; private set; }

    /// <summary>The sum of the invoice's adjustments, kept in step by <see cref="Adjust"/> only.</summary>
    public long AdjustmentTotal { get; private set; }

    public int AdjustmentCount { get; private set; }

    /// <summary>Other invoices of the Contract still owed when this one was issued.</summary>
    public long? PriorOutstanding { get; private set; }

    public DateTimeOffset? IssuedAt { get; private set; }
    public Guid? IssuedBy { get; private set; }
    public string? CancelReason { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }
    public Guid? CancelledBy { get; private set; }
    public uint Version { get; private set; }
    public IReadOnlyList<InvoiceLine> Lines => _lines.AsReadOnly();

    public long Total => _lines.Sum(line => line.Amount);

    /// <summary>What the invoice charges now: the issued total plus its adjustments.</summary>
    public long AdjustedTotal => (OriginalTotal ?? 0) + AdjustmentTotal;

    /// <summary>What the invoice charges now: the lines of a draft, the adjusted total once issued.</summary>
    public long CurrentTotal => OriginalTotal is null ? Total : AdjustedTotal;

    /// <summary>A draft can be issued only with a total above zero.</summary>
    public bool HasIssuableTotal => Total > 0;

    public bool IsDueOnOrAfter(DateOnly today) => DueDate >= today;

    /// <summary>
    /// An adjustment may not take the total below zero or below what is already allocated.
    /// </summary>
    public bool CanAdjustBy(long amount, long allocated) =>
        AdjustedTotal + amount >= Math.Max(0, allocated);

    public static string FormatCode(string propertyCode, int sequence) =>
        $"INV-{propertyCode}-{sequence:0000}";

    public static bool IsValidNote(string? value) =>
        TextRules.IsOptional(value, NoteMaxLength, allowNewlines: true);

    public static Invoice Draft(
        Guid propertyId,
        Guid contractId,
        Guid roomId,
        DateOnly month,
        InvoiceSnapshot snapshot,
        DateOnly dueDate,
        IEnumerable<InvoiceLine> lines,
        DateTimeOffset now
    ) => Create(propertyId, contractId, roomId, month, snapshot, dueDate, lines, now, false);

    /// <summary>The draft that closes a Contract after it ended.</summary>
    public static Invoice DraftSettlement(
        Guid propertyId,
        Guid contractId,
        Guid roomId,
        DateOnly month,
        InvoiceSnapshot snapshot,
        DateOnly dueDate,
        IEnumerable<InvoiceLine> lines,
        DateTimeOffset now
    ) => Create(propertyId, contractId, roomId, month, snapshot, dueDate, lines, now, true);

    private static Invoice Create(
        Guid propertyId,
        Guid contractId,
        Guid roomId,
        DateOnly month,
        InvoiceSnapshot snapshot,
        DateOnly dueDate,
        IEnumerable<InvoiceLine> lines,
        DateTimeOffset now,
        bool settlement
    )
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(lines);
        if (propertyId == Guid.Empty || contractId == Guid.Empty || roomId == Guid.Empty)
        {
            throw new ArgumentException("A Property, a Contract and a Room are required.");
        }
        if (month.Day != 1)
        {
            throw new ArgumentException("An invoice is for a month.", nameof(month));
        }
        var invoice = new Invoice
        {
            PropertyId = propertyId,
            ContractId = contractId,
            RoomId = roomId,
            Month = month,
            Status = InvoiceStatus.Draft,
            IsSettlement = settlement,
            DueDate = dueDate,
            ContractCode = snapshot.ContractCode,
            RoomCode = snapshot.RoomCode,
            RecipientTenantId = snapshot.RecipientTenantId,
            RecipientName = snapshot.RecipientName,
            RecipientPhone = snapshot.RecipientPhone,
            RecipientEmail = snapshot.RecipientEmail,
            BillingDay = snapshot.BillingDay,
            LastModified = now,
        };
        invoice._lines.AddRange(lines);
        invoice.Renumber();
        return invoice;
    }

    /// <summary>The total the draft would have with these manual lines in place of its own.</summary>
    public long TotalWith(IEnumerable<InvoiceLine> manualLines) =>
        _lines.Where(line => !line.Kind.IsManual()).Sum(line => line.Amount)
        + manualLines.Sum(line => line.Amount);

    /// <summary>Replaces the manual lines, the due date and the note of a draft.</summary>
    public LifecycleTransitionOutcome Save(
        DateOnly dueDate,
        string? note,
        IReadOnlyCollection<InvoiceLine> manualLines,
        DateTimeOffset now
    )
    {
        ArgumentNullException.ThrowIfNull(manualLines);
        if (Status != InvoiceStatus.Draft)
        {
            return LifecycleTransitionOutcome.InvalidCurrentState;
        }
        if (!IsValidNote(note))
        {
            throw new ArgumentException("A valid note is required.", nameof(note));
        }
        if (manualLines.Any(line => !line.Kind.IsManual()))
        {
            throw new ArgumentException("Only manual lines are replaced.", nameof(manualLines));
        }
        if (TotalWith(manualLines) < 0)
        {
            throw new ArgumentException("Discounts may not make the total negative.");
        }
        _lines.RemoveAll(line => line.Kind.IsManual());
        _lines.AddRange(manualLines);
        Renumber();
        DueDate = dueDate;
        Note = TextRules.Optional(note);
        LastModified = now;
        return LifecycleTransitionOutcome.Succeeded;
    }

    /// <summary>Draft to issued. The caller has checked the sources and took the number.</summary>
    public LifecycleTransitionOutcome Issue(
        string propertyCode,
        int sequence,
        DateOnly today,
        long priorOutstanding,
        Guid? actorId,
        DateTimeOffset now
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(propertyCode);
        ArgumentOutOfRangeException.ThrowIfLessThan(sequence, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(priorOutstanding);
        if (Status != InvoiceStatus.Draft)
        {
            return LifecycleTransitionOutcome.InvalidCurrentState;
        }
        if (!HasIssuableTotal)
        {
            throw new InvalidOperationException("An invoice needs a total above zero.");
        }
        if (!IsDueOnOrAfter(today))
        {
            throw new InvalidOperationException("The due date is before the issue date.");
        }
        Status = InvoiceStatus.Issued;
        Code = FormatCode(propertyCode, sequence);
        CodeSequence = sequence;
        IssueDate = today;
        OriginalTotal = Total;
        PriorOutstanding = priorOutstanding;
        IssuedAt = now;
        IssuedBy = actorId;
        LastModified = now;
        return LifecycleTransitionOutcome.Succeeded;
    }

    /// <summary>Cancels a draft and frees its sources for another draft.</summary>
    public LifecycleTransitionOutcome CancelDraft(
        string reason,
        Guid? actorId,
        DateTimeOffset now
    ) =>
        Status == InvoiceStatus.Draft
            ? Cancel(reason, actorId, now)
            : LifecycleTransitionOutcome.InvalidCurrentState;

    /// <summary>
    /// Changes what an issued invoice charges. The caller has checked that the invoice is issued
    /// and that <see cref="CanAdjustBy"/> holds.
    /// </summary>
    public InvoiceAdjustment Adjust(
        long amount,
        string description,
        string reason,
        long allocated,
        Guid? actorId,
        DateTimeOffset now
    ) => ApplyAdjustment(amount, description, reason, allocated, actorId, now, false);

    /// <summary>The system's reduction for prepaid days after the Contract ended.</summary>
    public InvoiceAdjustment ReduceForMoveOut(
        long amount,
        string description,
        string reason,
        long allocated,
        Guid? actorId,
        DateTimeOffset now
    ) => ApplyAdjustment(amount, description, reason, allocated, actorId, now, true);

    private InvoiceAdjustment ApplyAdjustment(
        long amount,
        string description,
        string reason,
        long allocated,
        Guid? actorId,
        DateTimeOffset now,
        bool moveOutReduction
    )
    {
        if (Status != InvoiceStatus.Issued)
        {
            throw new InvalidOperationException("Only an issued invoice can be adjusted.");
        }
        ArgumentOutOfRangeException.ThrowIfZero(amount);
        if (
            !TextRules.IsRequired(description, InvoiceAdjustment.DescriptionMaxLength)
            || !TextRules.IsRequired(reason, InvoiceAdjustment.ReasonMaxLength, allowNewlines: true)
        )
        {
            throw new ArgumentException("A description and a reason are required.");
        }
        if (!CanAdjustBy(amount, allocated))
        {
            throw new InvalidOperationException(
                "An adjustment cannot take the total below zero or below what is allocated."
            );
        }
        var adjustment = InvoiceAdjustment.Create(
            Id,
            amount,
            description,
            reason,
            actorId,
            now,
            moveOutReduction
        );
        AdjustmentTotal += amount;
        AdjustmentCount++;
        LastModified = now;
        return adjustment;
    }

    /// <summary>
    /// Cancels an issued invoice and frees its sources. The caller has checked that nothing is
    /// allocated to it and that it has no adjustments.
    /// </summary>
    public LifecycleTransitionOutcome CancelIssued(
        string reason,
        Guid? actorId,
        DateTimeOffset now
    ) =>
        Status == InvoiceStatus.Issued && AdjustmentCount == 0
            ? Cancel(reason, actorId, now)
            : LifecycleTransitionOutcome.InvalidCurrentState;

    private LifecycleTransitionOutcome Cancel(string reason, Guid? actorId, DateTimeOffset now)
    {
        if (!TextRules.IsRequired(reason, CancelReasonMaxLength, allowNewlines: true))
        {
            throw new ArgumentException("A reason is required.", nameof(reason));
        }
        Status = InvoiceStatus.Cancelled;
        CancelReason = reason.Trim();
        CancelledAt = now;
        CancelledBy = actorId;
        LastModified = now;
        foreach (var line in _lines)
        {
            line.IsSourceActive = false;
        }
        return LifecycleTransitionOutcome.Succeeded;
    }

    /// <summary>
    /// Marks the invoice as touched by a settlement. Allocations live on payments, so this
    /// makes two payments that allocate to the same invoice at once conflict instead of both
    /// passing the outstanding check.
    /// </summary>
    public void NoteSettlement(DateTimeOffset now) => LastModified = now;

    private void Renumber()
    {
        for (var index = 0; index < _lines.Count; index++)
        {
            _lines[index].SortOrder = index;
        }
    }
}
