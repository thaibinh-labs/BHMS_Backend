namespace BHMS_Backend.Infrastructure.Identity;

public sealed class UserPropertyScope
{
    public Guid UserId { get; set; }
    public Guid PropertyId { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset AssignedAtUtc { get; set; }
    public Guid AssignedByUserId { get; set; }
    public DateTimeOffset? DeactivatedAtUtc { get; set; }
    public Guid? DeactivatedByUserId { get; set; }
}
