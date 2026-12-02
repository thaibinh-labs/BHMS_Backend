using BHMS_Backend.Application.Common.Messages;

namespace BHMS_Backend.Application.Billing.Periods.Commands.OpenBillingPeriod;

public sealed class OpenBillingPeriodCommandValidator : AbstractValidator<OpenBillingPeriodCommand>
{
    public OpenBillingPeriodCommandValidator()
    {
        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
    }
}
