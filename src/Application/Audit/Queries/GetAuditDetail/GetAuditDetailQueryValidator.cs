namespace BHMS_Backend.Application.Audit;

public sealed class GetAuditDetailQueryValidator : AbstractValidator<GetAuditDetailQuery>
{
    public GetAuditDetailQueryValidator() => RuleFor(x => x.EventId).NotEmpty();
}
