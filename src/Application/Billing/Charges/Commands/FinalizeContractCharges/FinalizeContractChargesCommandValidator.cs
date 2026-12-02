using BHMS_Backend.Application.Common.Messages;

namespace BHMS_Backend.Application.Billing.Charges.Commands.FinalizeContractCharges;

public sealed class FinalizeContractChargesCommandValidator
    : AbstractValidator<FinalizeContractChargesCommand>
{
    public FinalizeContractChargesCommandValidator()
    {
        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.BillingPeriodId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.ContractId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
    }
}
