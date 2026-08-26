using Microsoft.AspNetCore.Identity;

namespace BHMS_Backend.Infrastructure.Identity;

public sealed class ApplicationUserRole : IdentityUserRole<string>
{
    public bool IsActive { get; set; } = true;
}
