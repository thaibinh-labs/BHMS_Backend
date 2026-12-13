using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Reports.Common;

namespace BHMS_Backend.Application.Reports.Financial.Queries.SearchDeposits;

public sealed class SearchDepositsQueryValidator : AbstractValidator<SearchDepositsQuery>
{
    public SearchDepositsQueryValidator()
    {
        Include(new PageRequestValidator<SearchDepositsQuery>());
        Include(new ReportSelectionValidator<SearchDepositsQuery>());
        RuleFor(query => query.ContractId)
            .Must(value => value != Guid.Empty)
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(query => query.RoomId)
            .Must(value => value != Guid.Empty)
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
    }
}
