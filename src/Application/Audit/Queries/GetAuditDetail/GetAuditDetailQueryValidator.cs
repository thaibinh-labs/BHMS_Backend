using BHMS_Backend.Application.Common.Messages;

namespace BHMS_Backend.Application.Audit;

public sealed class GetAuditDetailQueryValidator : AbstractValidator<GetAuditDetailQuery>
{
    public GetAuditDetailQueryValidator() =>
        RuleFor(x => x.EventId).NotEmpty().WithMessage(_ => CommonMessages.IdentifierInvalid);
}
