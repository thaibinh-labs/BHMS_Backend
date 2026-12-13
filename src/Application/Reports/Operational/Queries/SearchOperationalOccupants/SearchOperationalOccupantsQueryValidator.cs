using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Reports.Common;

namespace BHMS_Backend.Application.Reports.Operational.Queries.SearchOperationalOccupants;

public sealed class SearchOperationalOccupantsQueryValidator
    : AbstractValidator<SearchOperationalOccupantsQuery>
{
    public SearchOperationalOccupantsQueryValidator()
    {
        Include(new PageRequestValidator<SearchOperationalOccupantsQuery>());
        Include(new ReportSelectionValidator<SearchOperationalOccupantsQuery>());
        RuleFor(query => query.RoomId)
            .Must(value => value != Guid.Empty)
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
    }
}
