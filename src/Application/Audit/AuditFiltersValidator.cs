using BHMS_Backend.Application.Audit.Messages;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Messages;

namespace BHMS_Backend.Application.Audit;

public sealed class AuditFiltersValidator : AbstractValidator<AuditFilters>
{
    public AuditFiltersValidator()
    {
        RuleFor(x => x.PropertyId)
            .NotEqual(Guid.Empty)
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(x => x.ActorId)
            .NotEqual(Guid.Empty)
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(x => x.ResourceId)
            .NotEqual(Guid.Empty)
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(x => x.ActorKind)
            .Must(x => x is null or AuditActorKind.User or AuditActorKind.System)
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(x => x.Outcome)
            .Must(x => x is null or AuditOutcome.Succeeded or AuditOutcome.Denied)
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(x => x.ActorId)
            .Null()
            .WithMessage(_ => CommonMessages.ValueInvalid)
            .When(x => x.ActorKind == AuditActorKind.System);
        RuleFor(x => x.ResourceType)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.ValueRequired)
            .When(x => x.ResourceId.HasValue);
        RuleFor(x => x.Action)
            .MaximumLength(AuditLimits.ActionMaxLength)
            .WithMessage(_ =>
                MessageText.Format(CommonMessages.TextTooLong, AuditLimits.ActionMaxLength)
            );
        RuleFor(x => x.ResourceType)
            .MaximumLength(AuditLimits.ResourceTypeMaxLength)
            .WithMessage(_ =>
                MessageText.Format(CommonMessages.TextTooLong, AuditLimits.ResourceTypeMaxLength)
            );
        RuleFor(x => x.ReasonCode)
            .MaximumLength(AuditLimits.ReasonCodeMaxLength)
            .WithMessage(_ =>
                MessageText.Format(CommonMessages.TextTooLong, AuditLimits.ReasonCodeMaxLength)
            );
        RuleFor(x => x.WorkflowReference)
            .MaximumLength(AuditLimits.WorkflowReferenceMaxLength)
            .WithMessage(_ =>
                MessageText.Format(
                    CommonMessages.TextTooLong,
                    AuditLimits.WorkflowReferenceMaxLength
                )
            );
        RuleFor(x => x.Search)
            .MaximumLength(AuditReadLimits.SearchMaxLength)
            .WithMessage(_ =>
                MessageText.Format(CommonMessages.TextTooLong, AuditReadLimits.SearchMaxLength)
            );
        RuleFor(x => x.FromUtc)
            .Must((x, from) => from.HasValue == x.ToUtc.HasValue)
            .WithMessage(_ => AuditMessages.PairedDatesRequired);
        RuleFor(x => x.ToUtc)
            .Must((x, to) => !to.HasValue || x.FromUtc < to)
            .WithMessage(_ => AuditMessages.DateOrderInvalid);
    }
}
