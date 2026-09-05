using Microsoft.AspNetCore.Identity;

namespace BHMS_Backend.Infrastructure.Identity;

public sealed class ApplicationRole : IdentityRole<Guid>
{
    public ApplicationRole()
    {
        Id = Guid.CreateVersion7();
    }

    public bool IsProtected { get; set; }

    public bool IsDefault { get; set; }

    public bool IsActive { get; set; } = true;
}
