using BHMS_Backend.Application.Common.Messages;

namespace BHMS_Backend.Application.Billing.Charges.Commands.FinalizeBillingPeriod;

public sealed class FinalizeBillingPeriodCommandValidator
    : AbstractValidator<FinalizeBillingPeriodCommand>
{
    public FinalizeBillingPeriodCommandValidator()
    {
        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.BillingPeriodId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.Version)
            .GreaterThan(0u)
            .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, 1));
    }
}
