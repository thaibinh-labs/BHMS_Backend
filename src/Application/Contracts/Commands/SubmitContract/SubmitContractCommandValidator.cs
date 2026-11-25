using BHMS_Backend.Application.Common.Messages;

namespace BHMS_Backend.Application.Contracts.Commands.SubmitContract;

public sealed class SubmitContractCommandValidator : AbstractValidator<SubmitContractCommand>
{
    public SubmitContractCommandValidator()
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
