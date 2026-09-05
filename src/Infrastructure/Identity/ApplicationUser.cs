using Microsoft.AspNetCore.Identity;

namespace BHMS_Backend.Infrastructure.Identity;

public class ApplicationUser : IdentityUser<Guid>
{
    public ApplicationUser()
    {
        Id = Guid.CreateVersion7();
    }

    public bool IsActive { get; set; } = true;
}
