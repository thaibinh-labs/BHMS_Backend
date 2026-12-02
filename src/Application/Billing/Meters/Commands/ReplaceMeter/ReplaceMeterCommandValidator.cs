using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Validation;
using BHMS_Backend.Domain.Billing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Billing.Meters.Commands.ReplaceMeter;

public sealed class ReplaceMeterCommandValidator : AbstractValidator<ReplaceMeterCommand>
{
    public ReplaceMeterCommandValidator()
    {
        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.MeterId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.Code)
            .Must(value => BusinessCode.IsValid(value))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(command => command.Serial)
            .Must(Meter.IsValidSerial)
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(command => command.Note)
            .Must(Meter.IsValidNote)
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(command => command.FinalReadingValue)
            .GreaterThanOrEqualTo(0)
            .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, 0));
        RuleFor(command => command.InitialReadingValue)
            .GreaterThanOrEqualTo(0)
            .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, 0));
        RuleFor(command => command.Reason)
            .Must(value => BusinessReasonRules.IsValid(value))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(command => command.Version)
            .GreaterThan(0u)
            .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, 1));
    }
}
