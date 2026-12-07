using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Payments;

namespace BHMS_Backend.Application.Payments.Commands.RefundPayment;

public sealed class RefundPaymentCommandValidator : AbstractValidator<RefundPaymentCommand>
{
    public RefundPaymentCommandValidator()
    {
        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.PaymentId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.Version)
            .GreaterThan(0u)
            .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, 1));
        RuleFor(command => command.Amount)
            .GreaterThan(0)
            .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, 1));
        RuleFor(command => command.Method)
            .Must(value => PaymentValues.Methods.Contains(value))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(command => command.Reason)
            .Must(value =>
                TextRules.IsRequired(value, PaymentRefund.ReasonMaxLength, allowNewlines: true)
            )
            .WithMessage(_ => CommonMessages.ValueInvalid);
    }
}
