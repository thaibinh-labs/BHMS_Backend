namespace BHMS_Backend.Infrastructure.Identity;

public sealed class UserPropertyGrant
{
    public Guid UserId { get; set; }
    public Guid PropertyId { get; set; }
    public string CapabilityKey { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset LastModifiedAtUtc { get; set; }
    public Guid LastModifiedByUserId { get; set; }
}
