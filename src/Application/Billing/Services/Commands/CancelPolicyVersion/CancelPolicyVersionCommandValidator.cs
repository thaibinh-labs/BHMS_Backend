using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Validation;

namespace BHMS_Backend.Application.Billing.Services.Commands.CancelPolicyVersion;

public sealed class CancelPolicyVersionCommandValidator
    : AbstractValidator<CancelPolicyVersionCommand>
{
    public CancelPolicyVersionCommandValidator()
    {
        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.ServiceId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.VersionId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.Version)
            .GreaterThan(0u)
            .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, 1));
        RuleFor(command => command.Reason)
            .Must(value => BusinessReasonRules.IsValid(value))
            .WithMessage(_ => CommonMessages.ValueInvalid);
    }
}
