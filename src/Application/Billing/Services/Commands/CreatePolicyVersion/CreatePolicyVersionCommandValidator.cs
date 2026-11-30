using BHMS_Backend.Application.Billing.Messages;
using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Services.Commands.CreatePolicyVersion;

public sealed class CreatePolicyVersionCommandValidator
    : AbstractValidator<CreatePolicyVersionCommand>
{
    public CreatePolicyVersionCommandValidator()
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
    }
}
