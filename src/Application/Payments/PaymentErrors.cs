using BHMS_Backend.Application.Billing.Messages;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Payments;

internal static class PaymentErrors
{
    internal static ApplicationError NotFound(Guid id) =>
        ApplicationErrors.NotFound(ResourceNames.Payment, id, AuditReasonCode.TargetNotFound);

    internal static ApplicationError Concurrency() =>
        ApplicationErrors.Concurrency(denialReason: AuditReasonCode.PaymentConcurrencyConflict);

    internal static ApplicationError DateInFuture() =>
        ApplicationErrors.Validation(
            PaymentFields.PaymentDate,
            BillingMessages.PaymentDateInFuture
        );

    internal static ApplicationError ReferenceRequired() =>
        ApplicationErrors.Validation(
            PaymentFields.Reference,
            BillingMessages.PaymentReferenceRequired
        );

    internal static ApplicationError ExceedsPayment() =>
        ApplicationErrors.Validation(
            PaymentFields.Allocations,
            BillingMessages.PaymentAllocationExceedsPayment
        );

    internal static ApplicationError ExceedsOutstanding() =>
        ApplicationErrors.Validation(
            PaymentFields.Allocations,
            BillingMessages.PaymentAllocationExceedsOutstanding
        );

    internal static ApplicationError DuplicateInvoice() =>
        ApplicationErrors.Validation(
            PaymentFields.Allocations,
            BillingMessages.PaymentDuplicateInvoice
        );

    internal static ApplicationError NotAllocatable() =>
        ApplicationErrors.Lifecycle(
            BillingMessages.PaymentInvoiceNotAllocatable,
            AuditReasonCode.PaymentConcurrencyConflict
        );

    internal static ApplicationError NotCorrectable() =>
        ApplicationErrors.Lifecycle(
            BillingMessages.PaymentNotCorrectable,
            AuditReasonCode.PaymentConcurrencyConflict
        );

    internal static ApplicationError AllocationNotActive() =>
        ApplicationErrors.Validation(
            PaymentFields.AllocationId,
            BillingMessages.PaymentAllocationNotActive
        );

    internal static ApplicationError RefundExceeds() =>
        ApplicationErrors.Validation(PaymentFields.Amount, BillingMessages.PaymentRefundExceeds);

    internal static ApplicationError ContractNotFound() =>
        ApplicationErrors.Validation(
            PaymentFields.ContractId,
            BillingMessages.PaymentContractNotFound
        );
}
