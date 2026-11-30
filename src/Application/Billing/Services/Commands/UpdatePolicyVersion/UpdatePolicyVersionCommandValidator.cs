using BHMS_Backend.Application.Billing.Messages;
using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Validation;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Services.Commands.UpdatePolicyVersion;

public sealed class UpdatePolicyVersionCommandValidator
    : AbstractValidator<UpdatePolicyVersionCommand>
{
    public UpdatePolicyVersionCommandValidator()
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
        RuleFor(command => command.StartMonth)
            .Must(value => ServicePolicyVersion.TryParseMonth(value, out _))
            .WithMessage(_ => BillingMessages.MonthInvalid);
        RuleFor(command => command.Method)
            .Must(value => ServiceValues.TryParseMethod(value, out _))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(command => command.UnitPrice)
            .Must(
                (command, _) =>
                    !ServiceValues.TryParseMethod(command.Method, out var method)
                    || ServicePolicyVersion.IsValidPrice(
                        method,
                        command.UnitPrice,
                        command.FixedAmount
                    )
            )
            .WithMessage(_ => BillingMessages.PriceInvalid);
        RuleFor(command => command.Note)
            .Must(ServicePolicyVersion.IsValidNote)
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(command => command.Version)
            .GreaterThan(0u)
            .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, 1));
        RuleFor(command => command.Reason)
            .Must(value => value is null || BusinessReasonRules.IsValid(value))
            .WithMessage(_ => CommonMessages.ValueInvalid);
    }
}
