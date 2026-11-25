namespace BHMS_Backend.Application.Common.Auditing;

public static class AuditAction
{
    public const string CreateRoom = "room.create";
    public const string UpdateRoom = "room.update";
    public const string DeactivateRoom = "room.deactivate";
    public const string ReactivateRoom = "room.reactivate";

    public const string CreateTenant = "tenant.create";
    public const string UpdateTenant = "tenant.update";
    public const string LinkTenant = "tenant.link";
    public const string EndTenantLink = "tenant.end_link";
    public const string DeactivateTenant = "tenant.deactivate";
    public const string ReactivateTenant = "tenant.reactivate";
    public const string SetTenantAttachment = "tenant.attachment_set";
    public const string RemoveTenantAttachment = "tenant.attachment_remove";

    public const string CreateContract = "contract.create";
    public const string UpdateContract = "contract.update";
    public const string SubmitContract = "contract.submit";
    public const string ReviseContract = "contract.revise";
    public const string SaveContractParticipants = "contract.participants_save";
    public const string RecordContractDeposit = "contract.deposit_record";
    public const string VoidContractDeposit = "contract.deposit_void";
    public const string ActivateContract = "contract.activate";
    public const string ConfirmContractMoveIn = "contract.move_in_confirm";
    public const string CancelContract = "contract.cancel";
    public const string CloseContract = "contract.close";
    public const string AddContractAttachment = "contract.attachment_add";
    public const string RemoveContractAttachment = "contract.attachment_remove";

    public const string ReplaceUserAccess = "access.user.replace";

    public const string ReplacePropertyAccess = "access.property.replace";

    public const string ResetDevelopmentAccess = "access.development.reset";

    public const string CreateUser = "identity.user.create";

    public const string UpdateUserProfile = "identity.user.profile.update";

    public const string ResetUserPassword = "identity.user.password.reset";

    public const string ChangeUserPassword = "identity.user.password.change";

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
