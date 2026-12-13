using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Reports.Common;
using BHMS_Backend.Domain.Invoices;
using BHMS_Backend.Domain.Payments;

namespace BHMS_Backend.Application.Reports.Financial;

/// <summary>What a fact is; the payment method is part of it so a set of facts stays integers only.</summary>
internal enum FactKind
{
    CollectedCash = 0,
    CollectedBankTransfer = 1,
    RefundedCash = 2,
    RefundedBankTransfer = 3,
    Invoiced = 4,
}

internal static class FactKinds
{
    internal static bool IsCollected(FactKind kind) =>
        kind is FactKind.CollectedCash or FactKind.CollectedBankTransfer;

    internal static bool IsRefunded(FactKind kind) =>
        kind is FactKind.RefundedCash or FactKind.RefundedBankTransfer;

    internal static bool IsBankTransfer(FactKind kind) =>
        kind is FactKind.CollectedBankTransfer or FactKind.RefundedBankTransfer;
}

/// <summary>One dated money fact of a Property, so every figure of a period comes from one scan.</summary>
internal sealed class Fact
{
    public required Guid PropertyId { get; init; }
    public required FactKind Kind { get; init; }
    public required DateOnly Date { get; init; }
    public required long Amount { get; init; }
}

internal static class FinancialFacts
{
    /// <summary>
    /// Collected Payments by Payment date, refunds by refund date and issued Invoices by issue
    /// date, from <paramref name="first"/> to <paramref name="last"/>. Voided Payments, and draft or
    /// cancelled Invoices, are never facts. A refund has no Property of its own, so it is joined
    /// through its Payment.
    /// </summary>
    internal static IQueryable<Fact> Between(
        IApplicationDbContext context,
        ReportScope scope,
        DateOnly first,
        DateOnly last
    )
    {
        var payments = scope.Apply(context.Payments.AsNoTracking(), payment => payment.PropertyId);
        var collected = payments
            .Where(payment =>
                payment.VoidedAt == null
                && payment.PaymentDate >= first
                && payment.PaymentDate <= last
            )
            .Select(payment => new Fact
            {
                PropertyId = payment.PropertyId,
                Kind =
                    payment.Method == PaymentMethod.Cash
                        ? FactKind.CollectedCash
                        : FactKind.CollectedBankTransfer,
                Date = payment.PaymentDate,
                Amount = payment.Amount,
            });
        var refunded =
            from refund in context.PaymentRefunds.AsNoTracking()
            where refund.RefundDate >= first && refund.RefundDate <= last
            join payment in payments on refund.PaymentId equals payment.Id
            select new Fact
            {
                PropertyId = payment.PropertyId,
                Kind =
                    refund.Method == PaymentMethod.Cash
                        ? FactKind.RefundedCash
                        : FactKind.RefundedBankTransfer,
                Date = refund.RefundDate,
                Amount = refund.Amount,
            };
        var invoiced = scope
            .Apply(context.Invoices.AsNoTracking(), invoice => invoice.PropertyId)
            .Where(invoice =>
                invoice.Status == InvoiceStatus.Issued
                && invoice.IssueDate >= first
                && invoice.IssueDate <= last
            )
            .Select(invoice => new Fact
            {
                PropertyId = invoice.PropertyId,
                Kind = FactKind.Invoiced,
                Date = invoice.IssueDate!.Value,
                Amount = (invoice.OriginalTotal ?? 0) + invoice.AdjustmentTotal,
            });
        return collected.Concat(refunded).Concat(invoiced);
    }
}
