using BHMS_Backend.Application.Audit.Messages;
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
        RuleFor(x => x.Action).MaximumLength(AuditLimits.ActionMaxLength);
        RuleFor(x => x.ResourceType).MaximumLength(AuditLimits.ResourceTypeMaxLength);
        RuleFor(x => x.ReasonCode).MaximumLength(AuditLimits.ReasonCodeMaxLength);
        RuleFor(x => x.WorkflowReference).MaximumLength(AuditLimits.WorkflowReferenceMaxLength);
        RuleFor(x => x.Search).MaximumLength(AuditReadLimits.SearchMaxLength);
        RuleFor(x => x.FromUtc)
            .Must((x, from) => from.HasValue == x.ToUtc.HasValue)
            .WithMessage(_ => AuditMessages.PairedDatesRequired);
        RuleFor(x => x.ToUtc)
            .Must((x, to) => !to.HasValue || x.FromUtc < to)
            .WithMessage(_ => AuditMessages.DateOrderInvalid);
    }
}

public sealed class GetAuditEventsQueryValidator : AbstractValidator<GetAuditEventsQuery>
{
    public GetAuditEventsQueryValidator()
    {
        RuleFor(x => x.ToFilters())
            .SetValidator(new AuditFiltersValidator())
            .OverridePropertyName(string.Empty);
        RuleFor(x => x.Limit)
            .InclusiveBetween(1, AuditReadLimits.EventsMaxLimit)
            .When(x => x.Limit.HasValue);
        RuleFor(x => x.Cursor).MaximumLength(AuditReadLimits.CursorMaxLength);
    }
}

public sealed class GetAuditActorsQueryValidator : AbstractValidator<GetAuditActorsQuery>
{
    public GetAuditActorsQueryValidator()
    {
        RuleFor(x => x.ToFilters())
            .SetValidator(new AuditFiltersValidator())
            .OverridePropertyName(string.Empty);
        RuleFor(x => x.Limit)
            .InclusiveBetween(1, AuditReadLimits.ActorsMaxLimit)
            .When(x => x.Limit.HasValue);
        RuleFor(x => x.Cursor).MaximumLength(AuditReadLimits.CursorMaxLength);
    }
}

public sealed class GetAuditDetailQueryValidator : AbstractValidator<GetAuditDetailQuery>
{
    public GetAuditDetailQueryValidator() => RuleFor(x => x.EventId).NotEmpty();
}
