using BHMS_Backend.Application.Billing.Messages;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Billing.Readings;

internal static class ReadingErrors
{
    internal static ApplicationError AlreadyRecorded() =>
        ApplicationErrors.Duplicate(
            BillingMessages.ReadingAlreadyRecorded,
            AuditReasonCode.MeterReadingLifecycleConflict
        );

    internal static ApplicationError NotCorrectable() =>
        ApplicationErrors.Lifecycle(
            BillingMessages.ReadingNotCorrectable,
            AuditReasonCode.MeterReadingLifecycleConflict
        );

    internal static ApplicationError Validation(string field, string message) =>
        ApplicationErrors.Validation(field, message);
}
