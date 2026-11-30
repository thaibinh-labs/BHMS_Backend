using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Domain.Billing;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Billing.Meters.Queries.SearchMeters;

public sealed class SearchMetersQueryValidator : AbstractValidator<SearchMetersQuery>
{
    public SearchMetersQueryValidator()
    {
        Include(new PageRequestValidator<SearchMetersQuery>());
        RuleFor(query => query.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(query => query.RoomId)
            .Must(value => value != Guid.Empty)
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(query => query.Code)
            .Must(value => TextRules.FitsAfterTrimming(value, BusinessCode.MaxLength))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(query => query.Serial)
            .Must(value => TextRules.FitsAfterTrimming(value, Meter.SerialMaxLength))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(query => query.Utility)
            .Must(value => value is null || MeterValueExtensions.TryParseUtility(value, out _))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(query => query.Status)
            .Must(value => value is null || MeterValueExtensions.TryParseStatus(value, out _))
            .WithMessage(_ => CommonMessages.ValueInvalid);
    }
}
