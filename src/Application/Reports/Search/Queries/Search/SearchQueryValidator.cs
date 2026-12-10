using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Reports.Search.Messages;

namespace BHMS_Backend.Application.Reports.Search.Queries.Search;

public sealed class SearchQueryValidator : AbstractValidator<SearchQuery>
{
    public SearchQueryValidator()
    {
        RuleFor(query => query.Term)
            .Must(SearchTerm.IsValidLength)
            .WithMessage(_ =>
                MessageText.Format(
                    SearchMessages.TermLength,
                    SearchLimits.MinTermLength,
                    SearchLimits.MaxTermLength
                )
            );
        RuleFor(query => query.Kinds)
            .Must(kinds =>
                kinds is null
                || (
                    kinds.Count > 0
                    && kinds.Distinct().Count() == kinds.Count
                    && kinds.All(SearchKinds.All.Contains)
                )
            )
            .WithMessage(_ => SearchMessages.KindInvalid);
        RuleFor(query => query.PageSize)
            .Must(size => size is null or (>= 1 and <= SearchLimits.MaxPageSize))
            .WithMessage(_ =>
                MessageText.Format(CommonMessages.InclusiveRange, 1, SearchLimits.MaxPageSize)
            );
        RuleFor(query => query.DebtState)
            .Must(state => state is null || SearchDebtStates.All.Contains(state))
            .WithMessage(_ => SearchMessages.DebtStateInvalid);
    }
}
