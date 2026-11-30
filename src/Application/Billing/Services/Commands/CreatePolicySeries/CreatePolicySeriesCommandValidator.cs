using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Services.Commands.CreatePolicySeries;

public sealed class CreatePolicySeriesCommandValidator
    : AbstractValidator<CreatePolicySeriesCommand>
{
    public CreatePolicySeriesCommandValidator()
    {
        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.ServiceId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.Name)
            .Must(ServiceDefinition.IsValidName)
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(command => command.Timing)
            .Must(value => ServiceValues.TryParseTiming(value, out _))
            .WithMessage(_ => CommonMessages.ValueInvalid);
    }
}
