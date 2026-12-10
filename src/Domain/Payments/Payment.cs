using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Domain.Payments;

/// <summary>
/// Money received from a tenant, recorded by hand. It is never edited: what is still free to
/// allocate is its amount less its allocations, and a wrong one is corrected by a void, not by
/// an edit.
/// </summary>
public sealed class Payment : BaseAuditableEntity, IVersioned
{
    public const int ReferenceMaxLength = 100;
    public const int NoteMaxLength = 500;

    private readonly List<PaymentAllocation> _allocations = [];
    private readonly List<PaymentRefund> _refunds = [];

    private Payment() { }

    public Guid PropertyId { get; private set; }

    /// <summary>The Contract the money is for, when known; it helps find unallocated money.</summary>
    public Guid? ContractId { get; private set; }

    /// <summary>System-generated at record time, per Property, never reused.</summary>
    public string Code { get; private set; } = string.Empty;

    public int CodeSequence { get; private set; }
    public long Amount { get; private set; }
    public DateOnly PaymentDate { get; private set; }
    public PaymentMethod Method { get; private set; }

    /// <summary>Required for a bank transfer; a receipt number for cash.</summary>
    public string? Reference { get; private set; }

    public string? Note { get; private set; }
    public Guid? RecordedBy { get; private set; }
    public uint Version { get; private set; }
    public IReadOnlyList<PaymentAllocation> Allocations => _allocations.AsReadOnly();
    public IReadOnlyList<PaymentRefund> Refunds => _refunds.AsReadOnly();

    /// <summary>The payment this one replaces after a void.</summary>
    public Guid? ReplacesPaymentId { get; private set; }

    public DateTimeOffset? VoidedAt { get; private set; }
    public Guid? VoidedBy { get; private set; }
    public string? VoidReason { get; private set; }
    public bool IsVoided => VoidedAt is not null;

    /// <summary>What is set against invoices now; reversals are already taken off.</summary>
    public long Allocated => _allocations.Sum(allocation => allocation.Amount);

    public long Refunded => _refunds.Sum(refund => refund.Amount);

    public PaymentStatus Status => PaymentValues.StatusOf(IsVoided, Amount, Refunded);

    /// <summary>The part of the payment neither allocated to an invoice nor paid back.</summary>
    public long Unallocated => IsVoided ? 0 : Amount - Allocated - Refunded;

    public static string FormatCode(string propertyCode, int sequence) =>
        $"PAY-{propertyCode}-{sequence:0000}";

    public static bool IsValidReference(PaymentMethod method, string? reference) =>
        method == PaymentMethod.BankTransfer
            ? TextRules.IsRequired(reference, ReferenceMaxLength)
            : TextRules.IsOptional(reference, ReferenceMaxLength);

    public static bool IsValidNote(string? note) =>
        TextRules.IsOptional(note, NoteMaxLength, allowNewlines: true);

    public static Payment Record(
        Guid propertyId,
        Guid? contractId,
        string propertyCode,
        int sequence,
        long amount,
        DateOnly paymentDate,
        DateOnly today,
        PaymentMethod method,
        string? reference,
        string? note,
        Guid? actorId,
        DateTimeOffset now,
        Guid? replacesPaymentId = null
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(propertyCode);
        ArgumentOutOfRangeException.ThrowIfLessThan(sequence, 1);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(amount, 0);
        if (propertyId == Guid.Empty)
        {
            throw new ArgumentException("A Property is required.", nameof(propertyId));
        }
        if (paymentDate > today)
        {
            throw new ArgumentException(
                "A payment is not dated in the future.",
                nameof(paymentDate)
            );
        }
        if (!IsValidReference(method, reference))
        {
            throw new ArgumentException("A valid reference is required.", nameof(reference));
        }
        if (!IsValidNote(note))
        {
            throw new ArgumentException("A valid note is required.", nameof(note));
        }
        return new Payment
        {
            PropertyId = propertyId,
            ContractId = contractId,
            Code = FormatCode(propertyCode, sequence),
            CodeSequence = sequence,
            Amount = amount,
            PaymentDate = paymentDate,
            Method = method,
            Reference = TextRules.Optional(reference),
            Note = TextRules.Optional(note),
            RecordedBy = actorId,
            ReplacesPaymentId = replacesPaymentId,
            LastModified = now,
        };
    }

    /// <summary>Whether this much of the payment can still be allocated or refunded.</summary>
    public bool CanTake(long amount) => !IsVoided && amount <= Unallocated;

    /// <summary>Adds an allocation; the caller has checked the invoice and its outstanding.</summary>
    public PaymentAllocation Allocate(Guid invoiceId, long amount, DateTimeOffset now)
    {
        if (invoiceId == Guid.Empty)
        {
            throw new ArgumentException("An invoice is required.", nameof(invoiceId));
        }
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(amount, 0);
        if (!CanTake(amount))
        {
            throw new InvalidOperationException(
                "An allocation exceeds what is left of the payment."
            );
        }
        var allocation = PaymentAllocation.Create(Id, invoiceId, amount, now);
        _allocations.Add(allocation);
        LastModified = now;
        return allocation;
    }

    /// <summary>The allocations not yet reversed.</summary>
    public IEnumerable<PaymentAllocation> ActiveAllocations
    {
        get
        {
            var reversed = _allocations
                .Select(allocation => allocation.ReversesAllocationId)
                .OfType<Guid>()
                .ToHashSet();
            return _allocations.Where(allocation =>
                allocation.Amount > 0 && !reversed.Contains(allocation.Id)
            );
        }
    }

    /// <summary>Undoes one active allocation by adding its negative row.</summary>
    public LifecycleTransitionOutcome ReverseAllocation(
        Guid allocationId,
        string reason,
        DateTimeOffset now,
        out PaymentAllocation? reversal
    )
    {
        reversal = null;
        var original = ActiveAllocations.SingleOrDefault(allocation =>
            allocation.Id == allocationId
        );
        if (IsVoided || original is null)
        {
            return LifecycleTransitionOutcome.InvalidCurrentState;
        }
        RequireReason(reason, PaymentAllocation.ReasonMaxLength);
        reversal = PaymentAllocation.Reversal(original, reason, now);
        _allocations.Add(reversal);
        LastModified = now;
        return LifecycleTransitionOutcome.Succeeded;
    }

    /// <summary>
    /// Voids the payment: every active allocation is reversed and it counts for nothing from
    /// then on. A payment that was refunded cannot be voided.
    /// </summary>
    public LifecycleTransitionOutcome Void(
        string reason,
        Guid? actorId,
        DateTimeOffset now,
        out IReadOnlyList<PaymentAllocation> reversals
    )
    {
        reversals = [];
        if (IsVoided || _refunds.Count > 0)
        {
            return LifecycleTransitionOutcome.InvalidCurrentState;
        }
        RequireReason(reason, PaymentAllocation.ReasonMaxLength);
        var created = ActiveAllocations
            .ToList()
            .Select(original => PaymentAllocation.Reversal(original, reason, now))
            .ToList();
        _allocations.AddRange(created);
        reversals = created;
        VoidedAt = now;
        VoidedBy = actorId;
        VoidReason = reason.Trim();
        LastModified = now;
        return LifecycleTransitionOutcome.Succeeded;
    }

    /// <summary>Pays back part of the unallocated amount.</summary>
    public PaymentRefund Refund(
        long amount,
        DateOnly refundDate,
        DateOnly today,
        PaymentMethod method,
        string? reference,
        string reason,
        Guid? actorId,
        DateTimeOffset now
    )
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(amount, 0);
        if (!CanTake(amount))
        {
            throw new InvalidOperationException("A refund exceeds what is left of the payment.");
        }
        if (refundDate > today || !IsValidReference(method, reference))
        {
            throw new ArgumentException("The refund date or reference is not valid.");
        }
        RequireReason(reason, PaymentRefund.ReasonMaxLength);
        var refund = PaymentRefund.Create(
            Id,
            amount,
            refundDate,
            method,
            reference,
            reason,
            actorId,
            now
        );
        _refunds.Add(refund);
        LastModified = now;
        return refund;
    }

    private static void RequireReason(string reason, int maxLength)
    {
        if (!TextRules.IsRequired(reason, maxLength, allowNewlines: true))
        {
            throw new ArgumentException("A reason is required.", nameof(reason));
        }
    }
}
