using BHMS_Backend.Application.Common.Messages;

namespace BHMS_Backend.Application.Billing.Charges.Commands.RecordServiceUsage;

public sealed class RecordServiceUsageCommandValidator
    : AbstractValidator<RecordServiceUsageCommand>
{
    public RecordServiceUsageCommandValidator()
    {
        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.BillingPeriodId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.ContractId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.ServiceId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.Quantity)
            .GreaterThanOrEqualTo(0)
            .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, 0));
    }
}
