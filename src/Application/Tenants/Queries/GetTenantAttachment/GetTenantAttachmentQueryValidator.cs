using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Tenants.Queries.GetTenantAttachment;

public sealed class GetTenantAttachmentQueryValidator : AbstractValidator<GetTenantAttachmentQuery>
{
    public GetTenantAttachmentQueryValidator()
    {
        RuleFor(query => query.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(query => query.TenantId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(query => query.Side)
            .Must(value => AttachmentSide.IsValid(value))
            .WithMessage(_ => CommonMessages.ValueInvalid);
    }
}
