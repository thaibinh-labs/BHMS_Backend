namespace BHMS_Backend.Infrastructure.Identity;

public sealed class UserPropertyScope
{
    private UserPropertyScope() { }

    public UserPropertyScope(
        Guid userId,
        Guid propertyId,
        string role,
        Guid actorUserId,
        DateTimeOffset occurredAtUtc
    )
    {
        UserId = userId;
        PropertyId = propertyId;
        Role = role;
        IsActive = true;
        CreatedAtUtc = occurredAtUtc;
        CreatedByUserId = actorUserId;
        LastModifiedAtUtc = occurredAtUtc;
        LastModifiedByUserId = actorUserId;
    }

    public Guid UserId { get; private set; }
    public Guid PropertyId { get; private set; }
    public string Role { get; private set; } = string.Empty;

    public bool IsActive { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public Guid CreatedByUserId { get; private set; }
    public DateTimeOffset LastModifiedAtUtc { get; private set; }
    public Guid LastModifiedByUserId { get; private set; }

    public void SetRole(string role, Guid actorUserId, DateTimeOffset occurredAtUtc)
    {
        Role = role;
        SetActive(true, actorUserId, occurredAtUtc);
    }

    public void SetActive(bool isActive, Guid actorUserId, DateTimeOffset occurredAtUtc)
    {
        IsActive = isActive;
        LastModifiedAtUtc = occurredAtUtc;
        LastModifiedByUserId = actorUserId;
    }
}
