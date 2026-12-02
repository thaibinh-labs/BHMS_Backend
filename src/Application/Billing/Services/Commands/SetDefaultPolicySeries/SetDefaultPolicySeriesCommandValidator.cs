using BHMS_Backend.Application.Common.Messages;

namespace BHMS_Backend.Application.Billing.Services.Commands.SetDefaultPolicySeries;

public sealed class SetDefaultPolicySeriesCommandValidator
    : AbstractValidator<SetDefaultPolicySeriesCommand>
{
    public SetDefaultPolicySeriesCommandValidator()
    {
        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.ServiceId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.SeriesId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.Version)
            .GreaterThan(0u)
            .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, 1));
    }
}
