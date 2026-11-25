using BHMS_Backend.Application.Common.Messages;

namespace BHMS_Backend.Application.Contracts.Commands.ReviseContract;

public sealed class ReviseContractCommandValidator : AbstractValidator<ReviseContractCommand>
{
    public ReviseContractCommandValidator()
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
    }
}
