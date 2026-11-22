using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Contracts.Messages;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Contracts;

namespace BHMS_Backend.Application.Contracts.Commands.CloseContract;

public sealed class CloseContractCommandValidator : AbstractValidator<CloseContractCommand>
{
    public CloseContractCommandValidator(TimeProvider timeProvider)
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
        RuleFor(command => command.ActualEndDate)
            .Must(date => date <= BusinessCalendar.Today(timeProvider.GetUtcNow()))
            .WithMessage(_ => ContractMessages.EndDateInvalid);
        RuleFor(command => command.RoomTarget)
            .Must(Contract.IsValidRoomTarget)
            .WithMessage(_ => ContractMessages.RoomTargetInvalid);
        RuleFor(command => command.Reason)
            .Must(value => !string.IsNullOrWhiteSpace(value))
            .WithMessage(_ => CommonMessages.ValueRequired);
        RuleFor(command => command.Reason)
            .Must(Contract.IsValidReason)
            .WithMessage(_ => CommonMessages.ValueInvalid)
            .When(command => !string.IsNullOrWhiteSpace(command.Reason));
    }
}
