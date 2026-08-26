namespace BHMS_Backend.Infrastructure.Identity;

public sealed class RolePermission
{
    public string RoleId { get; set; } = string.Empty;

    public ApplicationRole Role { get; set; } = null!;

    public string PermissionKey { get; set; } = string.Empty;

    public PermissionDefinition Permission { get; set; } = null!;

    public bool IsActive { get; set; } = true;
}
