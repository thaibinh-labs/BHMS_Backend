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
        return Result<DebtTotalsDto>.Success(
            await DebtTotals.OfAsync(
                DebtFilter.Open(context, request, today),
                today,
                cancellationToken
            )
        );
    }
}
