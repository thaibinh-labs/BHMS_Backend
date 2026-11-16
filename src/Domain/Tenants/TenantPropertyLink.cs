namespace BHMS_Backend.Domain.Tenants;

/// <summary>Preparation link: "prepared at this Property", not "lives here". Only an active link grants reads.</summary>
public sealed class TenantPropertyLink : BaseEntity
{
    private TenantPropertyLink() { }

    public Guid TenantId { get; private set; }
    public Guid PropertyId { get; private set; }
    public DateTimeOffset StartedAt { get; private set; }
    public DateTimeOffset? EndedAt { get; private set; }

    public bool IsActive => EndedAt is null;

    internal static TenantPropertyLink Start(Guid tenantId, Guid propertyId, DateTimeOffset now)
    {
        if (propertyId == Guid.Empty)
        {
            throw new ArgumentException("A Property is required.", nameof(propertyId));
        }
        return new TenantPropertyLink
        {
            TenantId = tenantId,
            PropertyId = propertyId,
            StartedAt = now,
        };
    }

    public void End(DateTimeOffset now)
    {
        if (!IsActive)
        {
            throw new InvalidOperationException("The link has already ended.");
        }
        if (now < StartedAt)
        {
            throw new ArgumentException("A link cannot end before it starts.", nameof(now));
        }
        EndedAt = now;
    }
}
