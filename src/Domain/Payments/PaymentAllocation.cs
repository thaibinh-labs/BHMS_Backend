namespace BHMS_Backend.Domain.Payments;

/// <summary>Part of a payment set against one invoice. It is never edited or deleted.</summary>
public sealed class PaymentAllocation : BaseEntity
{
    private PaymentAllocation() { }

    public Guid PaymentId { get; private set; }
    public Guid InvoiceId { get; private set; }
    public long Amount { get; private set; }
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
}
