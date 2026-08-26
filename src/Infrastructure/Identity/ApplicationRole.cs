using Microsoft.AspNetCore.Identity;

namespace BHMS_Backend.Infrastructure.Identity;

public sealed class ApplicationRole : IdentityRole
{
    public bool IsProtected { get; set; }

    public bool IsDefault { get; set; }

    public bool IsActive { get; set; } = true;
}
