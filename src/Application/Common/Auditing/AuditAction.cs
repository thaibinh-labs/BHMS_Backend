namespace BHMS_Backend.Application.Common.Auditing;

public static class AuditAction
{
    public const string BootstrapOwner = "identity.bootstrap_owner";
    public const string SetUserStatus = "identity.user.status.set";
    public const string CreateRole = "access.role.create";
    public const string SetRoleCapabilities = "access.role.capabilities.set";
    public const string CreateProperty = "property.create";
    public const string UpdateProperty = "property.update";
    public const string DeactivateProperty = "property.deactivate";
    public const string ReactivateProperty = "property.reactivate";
    public const string CreateBuilding = "building.create";
    public const string UpdateBuilding = "building.update";
    public const string DeactivateBuilding = "building.deactivate";
    public const string ReactivateBuilding = "building.reactivate";
    public const string CreateFloor = "floor.create";
    public const string UpdateFloor = "floor.update";
    public const string DeactivateFloor = "floor.deactivate";
    public const string ReactivateFloor = "floor.reactivate";
}
