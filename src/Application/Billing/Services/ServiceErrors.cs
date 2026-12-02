using BHMS_Backend.Application.Billing.Messages;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Services;

internal static class ServiceErrors
{
    internal static ApplicationError DuplicateCode() =>
        ApplicationErrors.Duplicate(
            BillingMessages.DuplicateServiceCode,
            AuditReasonCode.ServiceDuplicateCode
        );

    internal static ApplicationError DuplicateUtility() =>
        ApplicationErrors.Duplicate(
            BillingMessages.DuplicateUtilityService,
            AuditReasonCode.ServiceDuplicateUtility
        );

    internal static ApplicationError Concurrency() =>
        ApplicationErrors.Concurrency(denialReason: AuditReasonCode.ServiceConcurrencyConflict);

    internal static ApplicationError Lifecycle() =>
        ApplicationErrors.Lifecycle(
            BillingMessages.ServiceLifecycleConflict,
            AuditReasonCode.ServiceLifecycleConflict
        );

    internal static ApplicationError StartTaken() =>
        ApplicationErrors.Lifecycle(
            BillingMessages.VersionStartTaken,
            AuditReasonCode.ServiceLifecycleConflict
        );

    internal static ApplicationError MethodNotAllowed() =>
        ApplicationErrors.Validation(ServiceFields.Method, BillingMessages.MethodNotAllowed);

    internal static ApplicationError ReasonRequired() =>
        ApplicationErrors.Validation(ServiceFields.Reason, BillingMessages.VersionReasonRequired);

    internal static ApplicationError NotFound(string resource, Guid id) =>
        ApplicationErrors.NotFound(resource, id, AuditReasonCode.TargetNotFound);

    /// <summary>A finalized charge already used the month, so no price may start in or before it.</summary>
    internal static ApplicationError MonthLocked(DateOnly month) =>
        ApplicationErrors.Lifecycle(
            MessageText.Format(
                BillingMessages.PriceMonthLocked,
                ServicePolicyVersion.MonthCode(month)
            ),
            AuditReasonCode.ServiceLifecycleConflict
        );

    internal static ApplicationError VersionUsed() =>
        ApplicationErrors.Lifecycle(
            BillingMessages.VersionUsed,
            AuditReasonCode.ServiceLifecycleConflict
        );
}
