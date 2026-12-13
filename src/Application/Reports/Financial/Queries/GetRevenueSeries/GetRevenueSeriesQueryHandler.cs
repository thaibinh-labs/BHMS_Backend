using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Reports.Common;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Invoices;

namespace BHMS_Backend.Application.Reports.Financial.Queries.GetRevenueSeries;

public sealed class GetRevenueSeriesQueryHandler(
    IApplicationDbContext context,
    ICurrentAccess access,
    TimeProvider timeProvider
) : IRequestHandler<GetRevenueSeriesQuery, Result<RevenueSeriesDto>>
{
    public async Task<Result<RevenueSeriesDto>> Handle(
        GetRevenueSeriesQuery request,
        CancellationToken cancellationToken
    )
    {
        if (!ReportScope.Reaches(access.Scope))
        {
            return Result<RevenueSeriesDto>.Failure(ApplicationErrors.Forbidden());
        }
        var scope = ReportScope.Resolve(request.PropertyIds, access.Scope);
        // The default end month is the business date of the snapshot the figures come from.
        await using var read = scope.IsEmpty
            ? null
            : await ReportReadScope.BeginAsync(context, timeProvider, cancellationToken);
        var generatedAt = read?.GeneratedAt ?? timeProvider.GetUtcNow();
        var end = request.To ?? BusinessCalendar.Today(generatedAt);
        var period = ReportPeriod.ForMonths(request.Months, end);
        if (period.IsFailure)
        {
            return Result<RevenueSeriesDto>.Failure(period.Error);
        }
        var sums = new Dictionary<(FactKind Kind, int Year, int Month), long>();
        IReadOnlyList<Guid> propertyIds = [];
        if (!scope.IsEmpty)
        {
            var rows = await FinancialFacts
                .Between(context, scope, period.Value.From, period.Value.To)
                .GroupBy(fact => new
                {
                    fact.Kind,
                    fact.Date.Year,
                    fact.Date.Month,
                })
                .Select(group => new
                {
                    group.Key.Kind,
                    group.Key.Year,
                    group.Key.Month,
                    Sum = group.Sum(fact => fact.Amount),
                })
                .ToListAsync(cancellationToken);
            foreach (var row in rows)
            {
                sums[(row.Kind, row.Year, row.Month)] = row.Sum;
            }
            propertyIds = scope.IsGlobal ? [] : scope.PropertyIds;
        }

        var months = new List<RevenueMonthDto>();
        for (var month = period.Value.From; month <= period.Value.To; month = month.AddMonths(1))
        {
            long Of(Func<FactKind, bool> kind) =>
                sums.Where(sum =>
                        kind(sum.Key.Kind)
                        && sum.Key.Year == month.Year
                        && sum.Key.Month == month.Month
                    )
                    .Sum(sum => sum.Value);
            months.Add(
                new(
                    InvoiceValues.MonthCode(month),
                    RevenueFiguresDto.Of(Of(FactKinds.IsCollected), Of(FactKinds.IsRefunded)),
                    Of(kind => kind == FactKind.Invoiced)
                )
            );
        }
        return Result<RevenueSeriesDto>.Success(new(generatedAt, propertyIds, months));
    }
}
