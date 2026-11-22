using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Contracts.Messages;
using BHMS_Backend.Domain.Contracts;

namespace BHMS_Backend.Application.Contracts.Commands.UpdateContract;

public sealed class UpdateContractCommandValidator : AbstractValidator<UpdateContractCommand>
{
    public UpdateContractCommandValidator()
    {
        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.ContractId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.RoomId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.Version)
            .GreaterThan(0u)
            .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, 1));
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
