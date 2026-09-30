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
}
