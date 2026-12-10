namespace BHMS_Backend.Domain.Invoices;

/// <summary>
/// An owner's change to what an issued invoice charges: an increase or a decrease, kept with
/// its reason. It is never edited or deleted; a wrong one is offset by another.
/// </summary>
public sealed class InvoiceAdjustment : BaseEntity
{
    public const int DescriptionMaxLength = 200;
    public const int ReasonMaxLength = 500;

    private InvoiceAdjustment() { }

    public Guid InvoiceId { get; private set; }

    /// <summary>Positive increases the invoice, negative decreases it.</summary>
    public long Amount { get; private set; }

    public string Description { get; private set; } = string.Empty;
    public string Reason { get; private set; } = string.Empty;

    /// <summary>True for the reduction the system makes for days after the Contract ended.</summary>
    public bool IsMoveOutReduction { get; private set; }

    public Guid? CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    internal static InvoiceAdjustment Create(
        Guid invoiceId,
        long amount,
        string description,
        string reason,
        Guid? actorId,
        DateTimeOffset now,
        bool moveOutReduction = false
    ) =>
        new()
        {
            InvoiceId = invoiceId,
            Amount = amount,
            Description = description.Trim(),
            Reason = reason.Trim(),
            IsMoveOutReduction = moveOutReduction,
            CreatedBy = actorId,
            CreatedAt = now,
        };
}
