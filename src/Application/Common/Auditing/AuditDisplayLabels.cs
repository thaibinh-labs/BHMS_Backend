using BHMS_Backend.Application.Audit.Messages;

namespace BHMS_Backend.Application.Common.Auditing;

internal static class AuditDisplayLabels
{
    internal static string Action(string code) =>
        code switch
        {
            AuditAction.CreateRoom => AuditDisplayMessages.CreateRoom,
            AuditAction.UpdateRoom => AuditDisplayMessages.UpdateRoom,
            AuditAction.SetRoomStatus => AuditDisplayMessages.SetRoomStatus,
            AuditAction.CreateTenant => AuditDisplayMessages.CreateTenant,
            AuditAction.UpdateTenant => AuditDisplayMessages.UpdateTenant,
            AuditAction.LinkTenant => AuditDisplayMessages.LinkTenant,
            AuditAction.EndTenantLink => AuditDisplayMessages.EndTenantLink,
            AuditAction.SetTenantStatus => AuditDisplayMessages.SetTenantStatus,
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
            AuditAction.AssignContractService => AuditDisplayMessages.AssignContractService,
            AuditAction.CreateMeter => AuditDisplayMessages.CreateMeter,
            AuditAction.UpdateMeter => AuditDisplayMessages.UpdateMeter,
            AuditAction.SetMeterStatus => AuditDisplayMessages.SetMeterStatus,
            AuditAction.ReplaceMeter => AuditDisplayMessages.ReplaceMeter,
            AuditAction.CorrectMeterReading => AuditDisplayMessages.CorrectMeterReading,
            AuditAction.OpenBillingPeriod => AuditDisplayMessages.OpenBillingPeriod,
            AuditAction.RecordPeriodicReadings => AuditDisplayMessages.RecordPeriodicReadings,
            AuditAction.CreateService => AuditDisplayMessages.CreateService,
            AuditAction.UpdateService => AuditDisplayMessages.UpdateService,
            AuditAction.CreatePolicySeries => AuditDisplayMessages.CreatePolicySeries,
            AuditAction.UpdatePolicySeries => AuditDisplayMessages.UpdatePolicySeries,
            AuditAction.SetDefaultPolicySeries => AuditDisplayMessages.SetDefaultPolicySeries,
            AuditAction.CreatePolicyVersion => AuditDisplayMessages.CreatePolicyVersion,
            AuditAction.UpdatePolicyVersion => AuditDisplayMessages.UpdatePolicyVersion,
            AuditAction.PublishPolicyVersion => AuditDisplayMessages.PublishPolicyVersion,
            AuditAction.CancelPolicyVersion => AuditDisplayMessages.CancelPolicyVersion,
            AuditAction.ReplaceUserAccess => AuditDisplayMessages.ReplaceUserAccess,
            AuditAction.CreateUser => AuditDisplayMessages.CreateUser,
            AuditAction.UpdateUserProfile => AuditDisplayMessages.UpdateUserProfile,
            AuditAction.ResetUserPassword => AuditDisplayMessages.ResetUserPassword,
            AuditAction.ChangeUserPassword => AuditDisplayMessages.ChangeUserPassword,
            AuditAction.BootstrapOwner => AuditDisplayMessages.BootstrapOwner,
            AuditAction.SetUserStatus => AuditDisplayMessages.SetUserStatus,
            AuditAction.CreateProperty => AuditDisplayMessages.CreateProperty,
            AuditAction.UpdateProperty => AuditDisplayMessages.UpdateProperty,
            AuditAction.SetPropertyStatus => AuditDisplayMessages.SetPropertyStatus,
            AuditAction.CreateBuilding => AuditDisplayMessages.CreateBuilding,
            AuditAction.UpdateBuilding => AuditDisplayMessages.UpdateBuilding,
            AuditAction.SetBuildingStatus => AuditDisplayMessages.SetBuildingStatus,
            AuditAction.CreateFloor => AuditDisplayMessages.CreateFloor,
            AuditAction.UpdateFloor => AuditDisplayMessages.UpdateFloor,
            AuditAction.SetFloorStatus => AuditDisplayMessages.SetFloorStatus,
            _ => code,
        };

    internal static string ResourceType(string code) =>
        code switch
        {
            AuditResourceType.User => AuditDisplayMessages.ResourceUser,
            AuditResourceType.Property => AuditDisplayMessages.ResourceProperty,
            AuditResourceType.Building => AuditDisplayMessages.ResourceBuilding,
            AuditResourceType.Floor => AuditDisplayMessages.ResourceFloor,
            AuditResourceType.Room => AuditDisplayMessages.ResourceRoom,
            AuditResourceType.Tenant => AuditDisplayMessages.ResourceTenant,
            AuditResourceType.Contract => AuditDisplayMessages.ResourceContract,
            AuditResourceType.Meter => AuditDisplayMessages.ResourceMeter,
            AuditResourceType.BillingPeriod => AuditDisplayMessages.ResourceBillingPeriod,
            AuditResourceType.Service => AuditDisplayMessages.ResourceService,
            _ => code,
        };
}
