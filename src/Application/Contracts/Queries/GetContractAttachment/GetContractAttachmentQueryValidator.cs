using BHMS_Backend.Application.Common.Messages;

namespace BHMS_Backend.Application.Contracts.Queries.GetContractAttachment;

public sealed class GetContractAttachmentQueryValidator
    : AbstractValidator<GetContractAttachmentQuery>
{
    public GetContractAttachmentQueryValidator()
    {
        RuleFor(query => query.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(query => query.ContractId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(query => query.AttachmentId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
    }
}
