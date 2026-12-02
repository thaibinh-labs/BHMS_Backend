using System.Globalization;
using BHMS_Backend.Application.Billing.Messages;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Charges;

internal static class ChargeErrors
{
    internal static ApplicationError UsageExists() =>
        ApplicationErrors.Duplicate(
            BillingMessages.UsageAlreadyRecorded,
            AuditReasonCode.BillingPeriodLifecycleConflict
        );

    internal static ApplicationError UsageServiceInvalid() =>
        ApplicationErrors.Validation(ChargeFields.ServiceId, BillingMessages.UsageServiceInvalid);

    internal static ApplicationError UsageNotCorrectable() =>
        ApplicationErrors.Lifecycle(
            BillingMessages.UsageNotCorrectable,
            AuditReasonCode.BillingPeriodLifecycleConflict
        );

    internal static ApplicationError Blocked(int count) =>
        ApplicationErrors.Lifecycle(
            MessageText.Format(BillingMessages.PeriodHasBlockers, count),
            AuditReasonCode.BillingPeriodLifecycleConflict
        );

    internal static ApplicationError PreviousOpen(string code) =>
        ApplicationErrors.Lifecycle(
            MessageText.Format(BillingMessages.PreviousPeriodOpen, code),
            AuditReasonCode.BillingPeriodLifecycleConflict
        );

    internal static ApplicationError NotEnded(BillingPeriod period) =>
        ApplicationErrors.Lifecycle(
            MessageText.Format(
                BillingMessages.PeriodNotEnded,
                period.EndDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            ),
            AuditReasonCode.BillingPeriodLifecycleConflict
        );

    internal static ApplicationError ContractFinalized() =>
        ApplicationErrors.Lifecycle(
            BillingMessages.ContractChargesFinalized,
            AuditReasonCode.BillingPeriodLifecycleConflict
        );

    internal static ApplicationError ContractNotEndedInPeriod() =>
        ApplicationErrors.Lifecycle(
            BillingMessages.ContractNotEndedInPeriod,
            AuditReasonCode.BillingPeriodLifecycleConflict
        );
}
