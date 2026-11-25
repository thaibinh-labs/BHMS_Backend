using BHMS_Backend.Application.Audit.Messages;

namespace BHMS_Backend.Application.Common.Auditing;

internal static class AuditDisplayLabels
{
    internal static string Action(string code) =>
        code switch
        {
            AuditAction.CreateRoom => AuditDisplayMessages.CreateRoom,
            AuditAction.UpdateRoom => AuditDisplayMessages.UpdateRoom,
            AuditAction.DeactivateRoom => AuditDisplayMessages.DeactivateRoom,
            AuditAction.ReactivateRoom => AuditDisplayMessages.ReactivateRoom,
            AuditAction.CreateTenant => AuditDisplayMessages.CreateTenant,
            AuditAction.UpdateTenant => AuditDisplayMessages.UpdateTenant,
            AuditAction.LinkTenant => AuditDisplayMessages.LinkTenant,
            AuditAction.EndTenantLink => AuditDisplayMessages.EndTenantLink,
            AuditAction.DeactivateTenant => AuditDisplayMessages.DeactivateTenant,
            AuditAction.ReactivateTenant => AuditDisplayMessages.ReactivateTenant,
            AuditAction.SetTenantAttachment => AuditDisplayMessages.SetTenantAttachment,
            AuditAction.RemoveTenantAttachment => AuditDisplayMessages.RemoveTenantAttachment,
            AuditAction.CreateContract => AuditDisplayMessages.CreateContract,
            AuditAction.UpdateContract => AuditDisplayMessages.UpdateContract,
            AuditAction.SubmitContract => AuditDisplayMessages.SubmitContract,
            AuditAction.ReviseContract => AuditDisplayMessages.ReviseContract,
            AuditAction.SaveContractParticipants => AuditDisplayMessages.SaveContractParticipants,
            AuditAction.RecordContractDeposit => AuditDisplayMessages.RecordContractDeposit,
            AuditAction.VoidContractDeposit => AuditDisplayMessages.VoidContractDeposit,
            AuditAction.ActivateContract => AuditDisplayMessages.ActivateContract,
            AuditAction.ConfirmContractMoveIn => AuditDisplayMessages.ConfirmContractMoveIn,
            AuditAction.CancelContract => AuditDisplayMessages.CancelContract,
            AuditAction.CloseContract => AuditDisplayMessages.CloseContract,
            AuditAction.AddContractAttachment => AuditDisplayMessages.AddContractAttachment,
            AuditAction.RemoveContractAttachment => AuditDisplayMessages.RemoveContractAttachment,
            AuditAction.ReplaceUserAccess => AuditDisplayMessages.ReplaceUserAccess,
            AuditAction.ReplacePropertyAccess => AuditDisplayMessages.ReplacePropertyAccess,
            AuditAction.ResetDevelopmentAccess => AuditDisplayMessages.ResetDevelopmentAccess,
            AuditAction.CreateUser => AuditDisplayMessages.CreateUser,
            AuditAction.UpdateUserProfile => AuditDisplayMessages.UpdateUserProfile,
            AuditAction.ResetUserPassword => AuditDisplayMessages.ResetUserPassword,
            AuditAction.ChangeUserPassword => AuditDisplayMessages.ChangeUserPassword,
            AuditAction.BootstrapOwner => AuditDisplayMessages.BootstrapOwner,
            AuditAction.SetUserStatus => AuditDisplayMessages.SetUserStatus,
            AuditAction.CreateRole => AuditDisplayMessages.CreateRole,
            AuditAction.SetRoleCapabilities => AuditDisplayMessages.SetRoleCapabilities,
            AuditAction.CreateProperty => AuditDisplayMessages.CreateProperty,
            AuditAction.UpdateProperty => AuditDisplayMessages.UpdateProperty,
            AuditAction.DeactivateProperty => AuditDisplayMessages.DeactivateProperty,
            AuditAction.ReactivateProperty => AuditDisplayMessages.ReactivateProperty,
            AuditAction.CreateBuilding => AuditDisplayMessages.CreateBuilding,
            AuditAction.UpdateBuilding => AuditDisplayMessages.UpdateBuilding,
            AuditAction.DeactivateBuilding => AuditDisplayMessages.DeactivateBuilding,
            AuditAction.ReactivateBuilding => AuditDisplayMessages.ReactivateBuilding,
            AuditAction.CreateFloor => AuditDisplayMessages.CreateFloor,
            AuditAction.UpdateFloor => AuditDisplayMessages.UpdateFloor,
            AuditAction.DeactivateFloor => AuditDisplayMessages.DeactivateFloor,
            AuditAction.ReactivateFloor => AuditDisplayMessages.ReactivateFloor,
            _ => code,
        };

    internal static string ResourceType(string code) =>
        code switch
        {
            AuditResourceType.Role => AuditDisplayMessages.ResourceRole,
            AuditResourceType.User => AuditDisplayMessages.ResourceUser,
            AuditResourceType.Property => AuditDisplayMessages.ResourceProperty,
            AuditResourceType.Building => AuditDisplayMessages.ResourceBuilding,
            AuditResourceType.Floor => AuditDisplayMessages.ResourceFloor,
            AuditResourceType.Room => AuditDisplayMessages.ResourceRoom,
            AuditResourceType.Tenant => AuditDisplayMessages.ResourceTenant,
            AuditResourceType.Contract => AuditDisplayMessages.ResourceContract,
            _ => code,
        };
}
