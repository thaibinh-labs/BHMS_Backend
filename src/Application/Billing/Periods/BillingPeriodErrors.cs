using BHMS_Backend.Application.Billing.Messages;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Billing.Periods;

internal static class BillingPeriodErrors
{
    internal static ApplicationError StartRequired() =>
        ApplicationErrors.Validation(
            BillingPeriodFields.StartDate,
            BillingMessages.PeriodStartRequired
        );

    internal static ApplicationError StartNotAllowed() =>
        ApplicationErrors.Validation(
            BillingPeriodFields.StartDate,
            BillingMessages.PeriodStartNotAllowed
        );

    internal static ApplicationError NotStarted(DateOnly start) =>
        ApplicationErrors.Lifecycle(
            MessageText.Format(BillingMessages.PeriodNotStarted, start.ToString("yyyy-MM-dd")),
            AuditReasonCode.BillingPeriodLifecycleConflict
        );

    internal static ApplicationError Duplicate() =>
        ApplicationErrors.Duplicate(
            BillingMessages.DuplicatePeriod,
            AuditReasonCode.BillingPeriodDuplicate
        );

    internal static ApplicationError Finalized() =>
        ApplicationErrors.Lifecycle(
            BillingMessages.PeriodFinalized,
            AuditReasonCode.BillingPeriodLifecycleConflict
        );
}
