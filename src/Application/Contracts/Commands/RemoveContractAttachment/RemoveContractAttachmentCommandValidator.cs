using BHMS_Backend.Application.Common.Messages;

namespace BHMS_Backend.Application.Contracts.Commands.RemoveContractAttachment;

public sealed class RemoveContractAttachmentCommandValidator
    : AbstractValidator<RemoveContractAttachmentCommand>
{
    public RemoveContractAttachmentCommandValidator()
    {
        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.ContractId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.AttachmentId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
    }
}
