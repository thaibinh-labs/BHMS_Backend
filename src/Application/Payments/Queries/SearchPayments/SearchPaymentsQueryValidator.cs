using BHMS_Backend.Application.Common.Pagination;

namespace BHMS_Backend.Application.Payments.Queries.SearchPayments;

public sealed class SearchPaymentsQueryValidator : AbstractValidator<SearchPaymentsQuery>
{
    public SearchPaymentsQueryValidator()
    {
        Include(new PageRequestValidator<SearchPaymentsQuery>());
        Include(new PaymentFilterValidator<SearchPaymentsQuery>());
    }
}
