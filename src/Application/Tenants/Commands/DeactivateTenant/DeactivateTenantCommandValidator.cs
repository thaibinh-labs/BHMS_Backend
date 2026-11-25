using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Validation;

namespace BHMS_Backend.Application.Tenants.Commands.DeactivateTenant;

public sealed class DeactivateTenantCommandValidator : AbstractValidator<DeactivateTenantCommand>
{
    public DeactivateTenantCommandValidator()
    {
        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.TenantId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.Version)
            .GreaterThan(0u)
            .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, 1));
        RuleFor(command => command.Reason)
            .Must(value => !string.IsNullOrWhiteSpace(value))
            .WithMessage(_ => CommonMessages.ValueRequired);
        RuleFor(command => command.Reason)
            .Must(BusinessReasonRules.IsValid)
            .WithMessage(_ => CommonMessages.ValueInvalid)
            .When(command => !string.IsNullOrWhiteSpace(command.Reason));
    }
}
