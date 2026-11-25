using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Contracts.Messages;
using BHMS_Backend.Domain.Common;

namespace BHMS_Backend.Application.Contracts.Commands.ConfirmMoveIn;

public sealed class ConfirmMoveInCommandValidator : AbstractValidator<ConfirmMoveInCommand>
{
    public ConfirmMoveInCommandValidator(TimeProvider timeProvider)
    {
        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.ContractId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.Version)
            .GreaterThan(0u)
            .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, 1));
        RuleFor(command => command.MoveInDate)
            .Must(date => date <= BusinessCalendar.Today(timeProvider.GetUtcNow()))
            .WithMessage(_ => ContractMessages.MoveInDateInvalid);
    }
}
