using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Contracts.Messages;
using BHMS_Backend.Domain.Contracts;

namespace BHMS_Backend.Application.Contracts.Commands.CreateContract;

public sealed class CreateContractCommandValidator : AbstractValidator<CreateContractCommand>
{
    public CreateContractCommandValidator()
    {
        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.RoomId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.PrimaryContractHolderTenantId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.PlannedEndDate)
            .Must((command, end) => Contract.IsValidDates(command.StartDate, end))
            .WithMessage(_ => ContractMessages.PlannedEndBeforeStart);
        ContractTermRules.Apply(
            this,
            command => command.RentAmount,
            command => command.BillingDay,
            command => command.ChargeStartBasis,
            command => command.AgreedDepositAmount,
            command => command.TextTerms,
            command => command.Note
        );
    }
}
