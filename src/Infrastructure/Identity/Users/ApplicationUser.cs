using Microsoft.AspNetCore.Identity;

namespace BHMS_Backend.Infrastructure.Identity;

public class ApplicationUser : IdentityUser<Guid>
{
    public ApplicationUser()
    {
        Id = Guid.CreateVersion7();
    }

    public Guid AccessVersion { get; set; } = Guid.NewGuid();
    public bool IsActive { get; set; } = true;
    public string? DisplayName { get; set; }
    public DateTimeOffset? CreatedAtUtc { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public DateTimeOffset? LastModifiedAtUtc { get; set; }
    public Guid? LastModifiedByUserId { get; set; }
}
