using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Periods.Queries.ListBillingPeriods;

public sealed class ListBillingPeriodsQueryHandler(IApplicationDbContext context)
    : IRequestHandler<ListBillingPeriodsQuery, Result<PagedResult<BillingPeriodDto>>>
{
    public Task<Result<PagedResult<BillingPeriodDto>>> Handle(
        ListBillingPeriodsQuery request,
        CancellationToken cancellationToken
    ) =>
        context
            .BillingPeriods.AsNoTracking()
            .Where(period => period.PropertyId == request.PropertyId)
            .OrderByDescending(period => period.StartDate)
            .ToPagedResultAsync(
                request,
                period => new BillingPeriodDto(
                    period.Id,
                    period.PropertyId,
                    period.Code,
                    period.StartDate,
                    period.EndDate,
                    period.Status.ToCanonicalValue(),
                    period.EndDate.AddDays(-BillingPeriod.ReadingWindowDays),
                    period.EndDate.AddDays(BillingPeriod.ReadingWindowDays),
                    period.Version
                ),
                cancellationToken
            );
}
