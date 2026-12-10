using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Reports.Common;

namespace BHMS_Backend.Application.Reports.Operational.Queries.SearchOperationalContracts;

public sealed class SearchOperationalContractsQueryValidator
    : AbstractValidator<SearchOperationalContractsQuery>
{
    public SearchOperationalContractsQueryValidator()
    {
        Include(new PageRequestValidator<SearchOperationalContractsQuery>());
        Include(new ReportSelectionValidator<SearchOperationalContractsQuery>());
        RuleFor(query => query.RoomId)
            .Must(value => value != Guid.Empty)
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(query => query.StartTo)
            .Must((query, to) => query.StartFrom is null || to is null || to >= query.StartFrom)
            .WithMessage(_ => CommonMessages.ValueInvalid);
    }
}
