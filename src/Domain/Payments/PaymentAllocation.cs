namespace BHMS_Backend.Domain.Payments;

/// <summary>
/// Part of a payment set against one invoice. It is never edited or deleted: undoing it adds
/// a reversal row with the negative amount, so every sum over allocations is already net.
/// </summary>
public sealed class PaymentAllocation : BaseEntity
{
    public const int ReasonMaxLength = 500;

    private PaymentAllocation() { }

    public Guid PaymentId { get; private set; }
    public Guid InvoiceId { get; private set; }

    /// <summary>Positive for an allocation, negative for the reversal of one.</summary>
    public long Amount { get; private set; }

    /// <summary>On a reversal, the allocation it undoes.</summary>
    public Guid? ReversesAllocationId { get; private set; }

    public string? Reason { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    internal static PaymentAllocation Create(
        Guid paymentId,
        Guid invoiceId,
        long amount,
        DateTimeOffset now
    ) =>
        new()
        {
            PaymentId = paymentId,
            InvoiceId = invoiceId,
            Amount = amount,
            CreatedAt = now,
        };

    internal static PaymentAllocation Reversal(
        PaymentAllocation original,
        string reason,
        DateTimeOffset now
    ) =>
        new()
        {
            PaymentId = original.PaymentId,
            InvoiceId = original.InvoiceId,
            Amount = -original.Amount,
            ReversesAllocationId = original.Id,
            Reason = reason.Trim(),
            CreatedAt = now,
        };
}
