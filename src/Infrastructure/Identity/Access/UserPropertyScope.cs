namespace BHMS_Backend.Infrastructure.Identity;

public sealed class UserPropertyScope
{
    private UserPropertyScope()
    {
    }

    public UserPropertyScope(
        Guid userId,
        Guid propertyId,
        Guid roleId,
        Guid actorUserId,
        DateTimeOffset occurredAtUtc)
    {
        UserId = userId;
        PropertyId = propertyId;
        RoleId = roleId;
        IsActive = true;
        CreatedAtUtc = occurredAtUtc;
        CreatedByUserId = actorUserId;
        LastModifiedAtUtc = occurredAtUtc;
        LastModifiedByUserId = actorUserId;
    }

    public Guid UserId { get; private set; }
    public Guid PropertyId { get; private set; }
    public Guid RoleId { get; private set; }

    public bool IsActive { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public Guid CreatedByUserId { get; private set; }
    public DateTimeOffset LastModifiedAtUtc { get; private set; }
    public Guid LastModifiedByUserId { get; private set; }

    public void SetRole(Guid roleId, Guid actorUserId, DateTimeOffset occurredAtUtc)
    {
        RoleId = roleId;
        SetActive(true, actorUserId, occurredAtUtc);
    }

    public void SetActive(bool isActive, Guid actorUserId, DateTimeOffset occurredAtUtc)
    {
        IsActive = isActive;
        LastModifiedAtUtc = occurredAtUtc;
        LastModifiedByUserId = actorUserId;
    }
}
