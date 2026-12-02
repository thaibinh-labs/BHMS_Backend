using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Validation;

namespace BHMS_Backend.Application.Billing.Charges.Commands.CorrectServiceUsage;

public sealed class CorrectServiceUsageCommandValidator
    : AbstractValidator<CorrectServiceUsageCommand>
{
    public CorrectServiceUsageCommandValidator()
    {
        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.BillingPeriodId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.ServiceUsageId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.Quantity)
            .GreaterThanOrEqualTo(0)
            .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, 0));
        RuleFor(command => command.Reason)
            .Must(value => BusinessReasonRules.IsValid(value))
            .WithMessage(_ => CommonMessages.ValueInvalid);
    }
}
