namespace BHMS_Backend.Domain.Payments;

/// <summary>
/// Money received from a tenant, recorded by hand. It is never edited: what is still free to
/// allocate is its amount less its allocations, and a wrong one is corrected by a later
/// checkpoint's void, not by an edit.
/// </summary>
public sealed class Payment : BaseAuditableEntity, IVersioned
{
    public const int ReferenceMaxLength = 100;
    public const int NoteMaxLength = 500;

    private readonly List<PaymentAllocation> _allocations = [];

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

    public long Allocated => _allocations.Sum(allocation => allocation.Amount);

    /// <summary>The part of the payment not yet allocated to any invoice.</summary>
    public long Unallocated => Amount - Allocated;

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
        DateTimeOffset now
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
            LastModified = now,
        };
    }

    /// <summary>Adds an allocation; the caller has checked the invoice and its outstanding.</summary>
    public PaymentAllocation Allocate(Guid invoiceId, long amount, DateTimeOffset now)
    {
        if (invoiceId == Guid.Empty)
        {
            throw new ArgumentException("An invoice is required.", nameof(invoiceId));
        }
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(amount, 0);
        if (amount > Unallocated)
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
}
