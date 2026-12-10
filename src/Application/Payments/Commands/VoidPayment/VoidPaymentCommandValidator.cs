using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Payments;

namespace BHMS_Backend.Application.Payments.Commands.VoidPayment;

public sealed class VoidPaymentCommandValidator : AbstractValidator<VoidPaymentCommand>
{
    public VoidPaymentCommandValidator()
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
        RuleFor(command => command.Reason)
            .Must(value =>
                TextRules.IsRequired(value, PaymentAllocation.ReasonMaxLength, allowNewlines: true)
            )
            .WithMessage(_ => CommonMessages.ValueInvalid);
        When(
            command => command.Replacement is not null,
            () =>
            {
                RuleFor(command => command.Replacement!.Amount)
                    .GreaterThan(0)
                    .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, 1));
                RuleFor(command => command.Replacement!.Method)
                    .Must(value => PaymentValues.Methods.Contains(value))
                    .WithMessage(_ => CommonMessages.ValueInvalid);
                RuleFor(command => command.Replacement!.Note)
                    .Must(Payment.IsValidNote)
                    .WithMessage(_ => CommonMessages.ValueInvalid);
                RuleFor(command => command.Replacement!.Allocations)
                    .SetValidator(new AllocationListValidator());
            }
        );
    }
}
