namespace BHMS_Backend.Application.Common.Auditing;

public static class AuditAction
{
    public const string CreateRoom = "room.create";
    public const string UpdateRoom = "room.update";
    public const string SetRoomStatus = "room.status.set";

    public const string CreateTenant = "tenant.create";
    public const string UpdateTenant = "tenant.update";
    public const string LinkTenant = "tenant.link";
    public const string EndTenantLink = "tenant.end_link";
    public const string SetTenantStatus = "tenant.status.set";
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
    public const string AssignContractService = "contract.service_assign";

    public const string CreateMeter = "meter.create";
    public const string UpdateMeter = "meter.update";
    public const string SetMeterStatus = "meter.status.set";
    public const string ReplaceMeter = "meter.replace";
    public const string CorrectMeterReading = "meter.reading_correct";
    public const string OpenBillingPeriod = "billing_period.open";
    public const string RecordPeriodicReadings = "billing_period.readings_record";
    public const string RecordServiceUsage = "billing_period.usage_record";
    public const string CorrectServiceUsage = "billing_period.usage_correct";
    public const string FinalizeBillingPeriod = "billing_period.finalize";
    public const string FinalizeContractCharges = "billing_period.contract_finalize";

    public const string CreateService = "service.create";
    public const string UpdateService = "service.update";
    public const string CreatePolicySeries = "service.series_create";
    public const string UpdatePolicySeries = "service.series_update";
    public const string SetDefaultPolicySeries = "service.series_default_set";
    public const string CreatePolicyVersion = "service.version_create";
    public const string UpdatePolicyVersion = "service.version_update";
    public const string PublishPolicyVersion = "service.version_publish";
    public const string CancelPolicyVersion = "service.version_cancel";

    public const string GenerateInvoiceDrafts = "invoice.drafts_generate";
    public const string SaveInvoiceDraft = "invoice.draft_save";
    public const string IssueInvoice = "invoice.issue";
    public const string CancelInvoiceDraft = "invoice.draft_cancel";
    public const string CreateSettlementInvoice = "invoice.settlement_create";
    public const string RecordPayment = "payment.record";
    public const string AllocatePayment = "payment.allocate";
    public const string AdjustInvoice = "invoice.adjust";
    public const string CancelIssuedInvoice = "invoice.cancel";
    public const string ReversePaymentAllocation = "payment.allocation_reverse";
    public const string VoidPayment = "payment.void";
    public const string RefundPayment = "payment.refund";

    public const string ReplaceUserAccess = "access.user.replace";

    public const string CreateUser = "identity.user.create";

    public const string UpdateUserProfile = "identity.user.profile.update";

    public const string ResetUserPassword = "identity.user.password.reset";

    public const string ChangeUserPassword = "identity.user.password.change";

    public const string BootstrapOwner = "identity.bootstrap_owner";

    public const string SetUserStatus = "identity.user.status.set";

    public const string CreateProperty = "property.create";

    public const string UpdateProperty = "property.update";

    public const string SetPropertyStatus = "property.status.set";

    public const string CreateBuilding = "building.create";

    public const string UpdateBuilding = "building.update";

    public const string SetBuildingStatus = "building.status.set";

    public const string CreateFloor = "floor.create";

    public const string UpdateFloor = "floor.update";

    public const string SetFloorStatus = "floor.status.set";
}
