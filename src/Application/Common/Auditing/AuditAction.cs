namespace BHMS_Backend.Application.Common.Auditing;

public static class AuditAction
{
    public const string BootstrapOwner = "identity.bootstrap_owner";
    public const string SetUserStatus = "identity.user.status.set";
    public const string CreateRole = "access.role.create";
    public const string SetRoleCapabilities = "access.role.capabilities.set";
    public const string SetUserRoles = "access.user.roles.set";
    public const string CreateProperty = "property.create";
}
