using BHMS_Backend.Application.Common.Auditing;

namespace BHMS_Backend.Application.Audit;

public sealed class AuditFiltersValidator : AbstractValidator<AuditFilters>
{
    public AuditFiltersValidator()
    {
        RuleFor(x => x.PropertyId).NotEqual(Guid.Empty);
        RuleFor(x => x.ActorId).NotEqual(Guid.Empty);
        RuleFor(x => x.ResourceId).NotEqual(Guid.Empty);
        RuleFor(x => x.ActorKind)
            .Must(x => x is null or AuditActorKind.User or AuditActorKind.System);
        RuleFor(x => x.Outcome)
            .Must(x => x is null or AuditOutcome.Succeeded or AuditOutcome.Denied);
        RuleFor(x => x.ActorId).Null().When(x => x.ActorKind == AuditActorKind.System);
        RuleFor(x => x.ResourceType).NotEmpty().When(x => x.ResourceId.HasValue);
        RuleFor(x => x.Action).MaximumLength(128);
        RuleFor(x => x.ResourceType).MaximumLength(128);
        RuleFor(x => x.ReasonCode).MaximumLength(128);
        RuleFor(x => x.WorkflowReference).MaximumLength(128);
        RuleFor(x => x.Search).MaximumLength(100);
        RuleFor(x => x.FromUtc)
            .Must((x, from) => from.HasValue == x.ToUtc.HasValue)
            .WithMessage("Both date boundaries must be supplied together.");
        RuleFor(x => x.ToUtc)
            .Must((x, to) => !to.HasValue || x.FromUtc < to)
            .WithMessage("The end must be later than the start.");
    }
}

public sealed class GetAuditEventsQueryValidator : AbstractValidator<GetAuditEventsQuery>
{
    public GetAuditEventsQueryValidator()
    {
        RuleFor(x => x.ToFilters())
            .SetValidator(new AuditFiltersValidator())
            .OverridePropertyName(string.Empty);
        RuleFor(x => x.Limit).InclusiveBetween(1, 100).When(x => x.Limit.HasValue);
        RuleFor(x => x.Cursor).MaximumLength(8192);
    }
}

public sealed class GetAuditActorsQueryValidator : AbstractValidator<GetAuditActorsQuery>
{
    public GetAuditActorsQueryValidator()
    {
        RuleFor(x => x.ToFilters())
            .SetValidator(new AuditFiltersValidator())
            .OverridePropertyName(string.Empty);
        RuleFor(x => x.Limit).InclusiveBetween(1, 50).When(x => x.Limit.HasValue);
        RuleFor(x => x.Cursor).MaximumLength(8192);
    }
}

public sealed class GetAuditDetailQueryValidator : AbstractValidator<GetAuditDetailQuery>
{
    public GetAuditDetailQueryValidator() => RuleFor(x => x.EventId).NotEmpty();
}
