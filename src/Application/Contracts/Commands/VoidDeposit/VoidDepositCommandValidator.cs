using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Domain.Contracts;

namespace BHMS_Backend.Application.Contracts.Commands.VoidDeposit;

public sealed class VoidDepositCommandValidator : AbstractValidator<VoidDepositCommand>
{
    public VoidDepositCommandValidator()
    {
        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.ContractId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.DepositId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.Reason)
            .Must(value => !string.IsNullOrWhiteSpace(value))
            .WithMessage(_ => CommonMessages.ValueRequired);
        RuleFor(command => command.Reason)
            .Must(ContractDeposit.IsValidVoidReason)
            .WithMessage(_ => CommonMessages.ValueInvalid)
            .When(command => !string.IsNullOrWhiteSpace(command.Reason));
    }
}
