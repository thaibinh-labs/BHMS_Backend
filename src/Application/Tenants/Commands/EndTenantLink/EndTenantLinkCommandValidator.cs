using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Validation;

namespace BHMS_Backend.Application.Tenants.Commands.EndTenantLink;

public sealed class EndTenantLinkCommandValidator : AbstractValidator<EndTenantLinkCommand>
{
    public EndTenantLinkCommandValidator()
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
        // Optional: a blank reason is the same as none.
        RuleFor(command => command.Reason)
            .Must(value => string.IsNullOrWhiteSpace(value) || BusinessReasonRules.IsValid(value))
            .WithMessage(_ => CommonMessages.ValueInvalid);
    }
}
