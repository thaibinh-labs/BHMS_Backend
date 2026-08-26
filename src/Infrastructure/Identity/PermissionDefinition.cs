namespace BHMS_Backend.Infrastructure.Identity;

public sealed class PermissionDefinition
{
    public string Key { get; set; } = string.Empty;

    public string Module { get; set; } = string.Empty;

    public string Action { get; set; } = string.Empty;

    public string Risk { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;

    public bool IsDeprecated { get; set; }
}
