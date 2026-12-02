using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Validation;

namespace BHMS_Backend.Application.Billing.Readings.Commands.CorrectMeterReading;

public sealed class CorrectMeterReadingCommandValidator
    : AbstractValidator<CorrectMeterReadingCommand>
{
    public CorrectMeterReadingCommandValidator()
    {
        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.MeterReadingId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.Value)
            .GreaterThanOrEqualTo(0)
            .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, 0));
        RuleFor(command => command.Reason)
            .Must(value => BusinessReasonRules.IsValid(value))
            .WithMessage(_ => CommonMessages.ValueInvalid);
    }
}
