namespace BHMS_Backend.Domain.Billing;

/// <summary>
/// The quantity of a <c>quantity</c> service a Contract used in a period. A wrong one is
/// superseded by a new record with a reason, never edited; a missing one counts as zero
/// (DEC-088).
/// </summary>
public sealed class ServiceUsage : BaseAuditableEntity
{
    public const int ReasonMaxLength = 500;

    private ServiceUsage() { }

    public Guid PropertyId { get; private set; }
    public Guid BillingPeriodId { get; private set; }
    public Guid ContractId { get; private set; }
    public Guid ServiceId { get; private set; }
    public long Quantity { get; private set; }
    public ReadingStatus Status { get; private set; }
    public string? Reason { get; private set; }
    public Guid? SupersededById { get; private set; }

    public static ServiceUsage Record(
        BillingPeriod period,
        Guid contractId,
        Guid serviceId,
        long quantity
    )
    {
        ArgumentNullException.ThrowIfNull(period);
        if (period.Status != BillingPeriodStatus.Open)
        {
            throw new InvalidOperationException("Usage belongs to an open period.");
        }
        if (contractId == Guid.Empty || serviceId == Guid.Empty)
        {
            throw new ArgumentException("A Contract and a service are required.");
        }
        ArgumentOutOfRangeException.ThrowIfNegative(quantity);
        return new ServiceUsage
        {
            PropertyId = period.PropertyId,
            BillingPeriodId = period.Id,
            ContractId = contractId,
            ServiceId = serviceId,
            Quantity = quantity,
            Status = ReadingStatus.Official,
        };
    }

    /// <summary>Replaces this record with a new quantity; this one stays, superseded.</summary>
    public ServiceUsage Correct(BillingPeriod period, long quantity, string reason)
    {
        if (Status != ReadingStatus.Official || period.Id != BillingPeriodId)
        {
            throw new InvalidOperationException(
                "Only an official usage of its period is corrected."
            );
        }
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new ArgumentException("A correction needs a reason.", nameof(reason));
        }
        var correction = Record(period, ContractId, ServiceId, quantity);
        correction.Reason = reason.Trim();
        Status = ReadingStatus.Superseded;
        SupersededById = correction.Id;
        return correction;
    }
}
