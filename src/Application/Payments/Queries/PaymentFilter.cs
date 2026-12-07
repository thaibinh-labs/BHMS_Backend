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
        return filter.UnallocatedOnly == true
            ? payments.Where(payment =>
                payment.Amount > payment.Allocations.Sum(allocation => allocation.Amount)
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
        RuleFor(query => query)
            .Must(query => query.From is null || query.To is null || query.From <= query.To)
            .WithMessage(_ => CommonMessages.ValueInvalid);
    }
}
