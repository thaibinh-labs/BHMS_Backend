using BHMS_Backend.Application.Billing.Messages;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Invoices;

internal static class InvoiceErrors
{
    internal static ApplicationError NotFound(Guid id) =>
        ApplicationErrors.NotFound(ResourceNames.Invoice, id, AuditReasonCode.TargetNotFound);

    internal static ApplicationError Concurrency() =>
        ApplicationErrors.Concurrency(denialReason: AuditReasonCode.InvoiceConcurrencyConflict);

    internal static ApplicationError NotDraft() =>
        ApplicationErrors.Lifecycle(
            BillingMessages.InvoiceNotDraft,
            AuditReasonCode.InvoiceLifecycleConflict
        );

    internal static ApplicationError SourceTaken() =>
        ApplicationErrors.Duplicate(
            BillingMessages.InvoiceSourceTaken,
            AuditReasonCode.InvoiceDuplicateSource
        );

    internal static ApplicationError TotalNegative() =>
        ApplicationErrors.Validation(InvoiceFields.Lines, BillingMessages.InvoiceTotalNegative);

    internal static ApplicationError TotalNotPositive() =>
        ApplicationErrors.Validation(InvoiceFields.Lines, BillingMessages.InvoiceTotalNotPositive);

    internal static ApplicationError DueDateInvalid() =>
        ApplicationErrors.Validation(InvoiceFields.DueDate, BillingMessages.InvoiceDueDateInvalid);

    internal static ApplicationError PricesChanged() =>
        ApplicationErrors.Lifecycle(
            BillingMessages.InvoicePricesChanged,
            AuditReasonCode.InvoiceLifecycleConflict
        );
}
