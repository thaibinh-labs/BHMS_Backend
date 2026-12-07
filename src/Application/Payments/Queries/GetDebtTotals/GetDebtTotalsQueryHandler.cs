using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Common;

namespace BHMS_Backend.Application.Payments.Queries.GetDebtTotals;

public sealed class GetDebtTotalsQueryHandler(
    IApplicationDbContext context,
    TimeProvider timeProvider
) : IRequestHandler<GetDebtTotalsQuery, Result<DebtTotalsDto>>
{
    public async Task<Result<DebtTotalsDto>> Handle(
        GetDebtTotalsQuery request,
        CancellationToken cancellationToken
    )
    {
        var today = BusinessCalendar.Today(timeProvider.GetUtcNow());
        var rows = await DebtFilter
            .Open(context, request, today)
            .Select(item => new { item.DueDate, Outstanding = item.Total - item.Paid })
            .ToListAsync(cancellationToken);
        return Result<DebtTotalsDto>.Success(
            new(
                rows.Count,
                rows.Sum(row => row.Outstanding),
                rows.Where(row => row.DueDate < today).Sum(row => row.Outstanding)
            )
        );
    }
}
