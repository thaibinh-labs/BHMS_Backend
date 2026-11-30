using BHMS_Backend.Application.Billing.Messages;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Billing.Meters;

internal static class MeterErrors
{
    internal static ApplicationError DuplicateCode() =>
        ApplicationErrors.Duplicate(
            BillingMessages.DuplicateMeterCode,
            AuditReasonCode.MeterDuplicateCode
        );

    internal static ApplicationError DuplicateSerial() =>
        ApplicationErrors.Duplicate(
            BillingMessages.DuplicateMeterSerial,
            AuditReasonCode.MeterDuplicateSerial
        );

    /// <summary>A covered Room already has an active Meter of the same kind and utility.</summary>
    internal static ApplicationError CoverageConflict() =>
        ApplicationErrors.Lifecycle(
            BillingMessages.MeterCoverageConflict,
            AuditReasonCode.MeterCoverageConflict
        );

    /// <summary>The same answer for a wrong count, a repeated Room and a Room of another Property.</summary>
    internal static ApplicationError CoverageInvalid() =>
        ApplicationErrors.Validation(MeterFields.RoomIds, BillingMessages.MeterCoverageInvalid);

    internal static ApplicationError Lifecycle() =>
        ApplicationErrors.Lifecycle(
            BillingMessages.MeterLifecycleConflict,
            AuditReasonCode.MeterLifecycleConflict
        );

    /// <summary>The Meter covers a rented Room and has no reading yet for an open period.</summary>
    internal static ApplicationError NeededByOpenPeriod(string periodCode) =>
        ApplicationErrors.Lifecycle(
            MessageText.Format(BillingMessages.MeterNeededByOpenPeriod, periodCode),
            AuditReasonCode.MeterLifecycleConflict
        );

    internal static ApplicationError Concurrency() =>
        ApplicationErrors.Concurrency(denialReason: AuditReasonCode.MeterConcurrencyConflict);

    internal static ApplicationError ReadingDateInvalid(string field, DateOnly? previous) =>
        ApplicationErrors.Validation(
            field,
            MessageText.Format(
                BillingMessages.ReadingDateInvalid,
                previous?.ToString("yyyy-MM-dd") ?? "-"
            )
        );

    internal static ApplicationError ReadingBelowPrevious(string field, long previous) =>
        ApplicationErrors.Validation(
            field,
            MessageText.Format(BillingMessages.ReadingValueBelowPrevious, previous)
        );
}
