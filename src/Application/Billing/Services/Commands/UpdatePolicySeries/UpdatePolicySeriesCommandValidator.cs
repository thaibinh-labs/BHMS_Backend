using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Services.Commands.UpdatePolicySeries;

public sealed class UpdatePolicySeriesCommandValidator
    : AbstractValidator<UpdatePolicySeriesCommand>
{
    public UpdatePolicySeriesCommandValidator()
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
        RuleFor(command => command.Name)
            .Must(ServiceDefinition.IsValidName)
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(command => command.Version)
            .GreaterThan(0u)
            .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, 1));
    }
}
