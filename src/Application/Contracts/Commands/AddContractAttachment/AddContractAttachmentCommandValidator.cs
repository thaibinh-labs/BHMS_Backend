using BHMS_Backend.Application.Common.Messages;

namespace BHMS_Backend.Application.Contracts.Commands.AddContractAttachment;

public sealed class AddContractAttachmentCommandValidator
    : AbstractValidator<AddContractAttachmentCommand>
{
    public AddContractAttachmentCommandValidator()
    {
        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.ContractId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
    }
}
