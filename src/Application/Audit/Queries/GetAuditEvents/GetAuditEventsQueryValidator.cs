using BHMS_Backend.Application.Common.Messages;

namespace BHMS_Backend.Application.Audit;

public sealed class GetAuditEventsQueryValidator : AbstractValidator<GetAuditEventsQuery>
{
    public GetAuditEventsQueryValidator()
    {
        RuleFor(x => x.ToFilters())
            .SetValidator(new AuditFiltersValidator())
            .OverridePropertyName(string.Empty);
        RuleFor(x => x.Limit)
            .InclusiveBetween(1, AuditReadLimits.EventsMaxLimit)
            .WithMessage(_ =>
                MessageText.Format(CommonMessages.InclusiveRange, 1, AuditReadLimits.EventsMaxLimit)
            )
            .When(x => x.Limit.HasValue);
        RuleFor(x => x.Cursor)
            .MaximumLength(AuditReadLimits.CursorMaxLength)
            .WithMessage(_ =>
                MessageText.Format(CommonMessages.TextTooLong, AuditReadLimits.CursorMaxLength)
            );
    }
}
