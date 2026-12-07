namespace BHMS_Backend.Domain.Payments;

/// <summary>Money paid back to the tenant out of a payment's unallocated amount. Never edited.</summary>
public sealed class PaymentRefund : BaseEntity
{
    public const int ReasonMaxLength = 500;

    private PaymentRefund() { }

    public Guid PaymentId { get; private set; }
    public long Amount { get; private set; }
    public DateOnly RefundDate { get; private set; }
    public PaymentMethod Method { get; private set; }
    public string? Reference { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public Guid? RecordedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    internal static PaymentRefund Create(
        Guid paymentId,
        long amount,
        DateOnly refundDate,
        PaymentMethod method,
        string? reference,
        string reason,
        Guid? actorId,
        DateTimeOffset now
    ) =>
        new()
        {
            PaymentId = paymentId,
            Amount = amount,
            RefundDate = refundDate,
            Method = method,
            Reference = TextRules.Optional(reference),
            Reason = reason.Trim(),
            RecordedBy = actorId,
            CreatedAt = now,
        };
}
