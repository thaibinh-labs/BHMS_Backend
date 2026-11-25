using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Contracts.Messages;
using BHMS_Backend.Domain.Common;

namespace BHMS_Backend.Application.Contracts.Commands.ActivateContract;

public sealed class ActivateContractCommandValidator : AbstractValidator<ActivateContractCommand>
{
    public ActivateContractCommandValidator(TimeProvider timeProvider)
    {
        DateOnly Today() => BusinessCalendar.Today(timeProvider.GetUtcNow());

        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.ContractId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.Version)
            .GreaterThan(0u)
            .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, 1));
        RuleFor(command => command.SignedOn)
            .Must(date => DateRules.IsNotInFuture(date, Today()))
            .WithMessage(_ => ContractMessages.SignedDateInvalid);
        RuleFor(command => command.MoveInDate)
            .Must(date => DateRules.IsNotInFuture(date, Today()))
            .WithMessage(_ => ContractMessages.MoveInDateInvalid);
    }
}
