using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Payments;

namespace BHMS_Backend.Application.Payments.Queries;

/// <summary>The filters a payment search and its totals share.</summary>
public interface IPaymentFilter
{
    Guid PropertyId { get; }
    Guid? ContractId { get; }
    string? Code { get; }
    DateOnly? From { get; }
    DateOnly? To { get; }
    string? Method { get; }
    bool? UnallocatedOnly { get; }
    string? Status { get; }
}

internal static class PaymentFilter
{
    internal static IQueryable<Payment> Apply(
        this IQueryable<Payment> payments,
        IPaymentFilter filter
    )
    {
        payments = payments.Where(payment => payment.PropertyId == filter.PropertyId);
        if (filter.ContractId is { } contractId)
        {
            payments = payments.Where(payment => payment.ContractId == contractId);
        }
        if (filter.Code?.Trim() is { Length: > 0 } code)
        {
            var upper = code.ToUpperInvariant();
            payments = payments.Where(payment => payment.Code.ToUpper().Contains(upper));
        }
        if (filter.From is { } from)
        {
            payments = payments.Where(payment => payment.PaymentDate >= from);
        }
        if (filter.To is { } to)
        {
            payments = payments.Where(payment => payment.PaymentDate <= to);
        }
        if (filter.Method is { } method)
        {
            var parsed = PaymentValues.ParseMethod(method);
            payments = payments.Where(payment => payment.Method == parsed);
        }
        payments = filter.Status switch
        {
            "voided" => payments.Where(payment => payment.VoidedAt != null),
            "recorded" => payments.Where(payment =>
                payment.VoidedAt == null && !payment.Refunds.Any()
            ),
            "partially_refunded" => payments.Where(payment =>
                payment.VoidedAt == null
                && payment.Refunds.Any()
                && payment.Refunds.Sum(refund => refund.Amount) < payment.Amount
            ),
            "refunded" => payments.Where(payment =>
                payment.VoidedAt == null
                && payment.Refunds.Sum(refund => refund.Amount) >= payment.Amount
            ),
            _ => payments,
        };
        return filter.UnallocatedOnly == true
            ? payments.Where(payment =>
                payment.VoidedAt == null
                && payment.Amount
                    > payment.Allocations.Sum(allocation => allocation.Amount)
                        + payment.Refunds.Sum(refund => refund.Amount)
            )
            : payments;
    }
}

internal sealed class PaymentFilterValidator<T> : AbstractValidator<T>
    where T : IPaymentFilter
{
    public PaymentFilterValidator()
    {
        RuleFor(query => query.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(query => query.ContractId)
            .Must(value => value != Guid.Empty)
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(query => query.Code)
            .Must(value => TextRules.FitsAfterTrimming(value, 64))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(query => query.Method)
            .Must(value => value is null || PaymentValues.Methods.Contains(value))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(query => query.Status)
            .Must(value => value is null || PaymentValues.Statuses.Contains(value))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(query => query)
            .Must(query => query.From is null || query.To is null || query.From <= query.To)
            .WithMessage(_ => CommonMessages.ValueInvalid);
    }
}
