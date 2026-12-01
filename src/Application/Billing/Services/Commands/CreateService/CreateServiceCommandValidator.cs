using BHMS_Backend.Application.Billing.Messages;
using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Domain.Billing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Billing.Services.Commands.CreateService;

public sealed class CreateServiceCommandValidator : AbstractValidator<CreateServiceCommand>
{
    public CreateServiceCommandValidator()
    {
        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.Code)
            .Must(value => BusinessCode.IsValid(value))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(command => command.Name)
            .Must(ServiceDefinition.IsValidName)
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(command => command.SeriesName)
            .Must(ServiceDefinition.IsValidName)
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(command => command.Category)
            .Must(value => ServiceValues.TryParseCategory(value, out _))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(command => command.Timing)
            .Must(value => ServiceValues.TryParseTiming(value, out _))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        When(
            command => command.InitialPrice is not null,
            () =>
            {
                RuleFor(command => command.InitialPrice!.StartMonth)
                    .Must(value => ServicePolicyVersion.TryParseMonth(value, out _))
                    .WithMessage(_ => BillingMessages.MonthInvalid);
                RuleFor(command => command.InitialPrice!.Method)
                    .Must(value => ServiceValues.TryParseMethod(value, out _))
                    .WithMessage(_ => CommonMessages.ValueInvalid);
                RuleFor(command => command.InitialPrice!.UnitPrice)
                    .Must(
                        (command, _) =>
                            !ServiceValues.TryParseMethod(
                                command.InitialPrice!.Method,
                                out var method
                            )
                            || ServicePolicyVersion.IsValidPrice(
                                method,
                                command.InitialPrice.UnitPrice,
                                command.InitialPrice.FixedAmount
                            )
                    )
                    .WithMessage(_ => BillingMessages.PriceInvalid);
            }
        );
    }
}
