using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Payments.Queries;
using BHMS_Backend.Application.Reports.Common;
using BHMS_Backend.Domain.Common;

namespace BHMS_Backend.Application.Reports.Financial.Queries.GetDebtBreakdown;

public sealed class GetDebtBreakdownQueryHandler(
    IApplicationDbContext context,
    ICurrentAccess access,
    TimeProvider timeProvider
) : IRequestHandler<GetDebtBreakdownQuery, Result<DebtBreakdownDto>>
{
    public async Task<Result<DebtBreakdownDto>> Handle(
        GetDebtBreakdownQuery request,
        CancellationToken cancellationToken
    )
    {
        if (!ReportScope.Reaches(access.Scope))
        {
            return Result<DebtBreakdownDto>.Failure(ApplicationErrors.Forbidden());
        }
        var scope = ReportScope.Resolve(request.PropertyIds, access.Scope);
        if (scope.IsEmpty)
        {
            return Result<DebtBreakdownDto>.Success(
                new(timeProvider.GetUtcNow(), [], new(0, 0, 0, 0), new(0, 0, 0), [])
            );
        }

        await using var read = await ReportReadScope.BeginAsync(
            context,
            timeProvider,
            cancellationToken
        );
        var today = BusinessCalendar.Today(read.GeneratedAt);
        var open = DebtFilter.Open(context, scope, NoDebtCriteria.Instance, today);
        var overview = await DebtTotals.OverviewAsync(open, today, cancellationToken);
        var rooms = open.GroupBy(item => new
            {
                item.PropertyId,
                item.RoomId,
                item.RoomCode,
            })
            .Select(group => new
            {
                group.Key.PropertyId,
                group.Key.RoomId,
                group.Key.RoomCode,
                Outstanding = group.Sum(item => item.Total - item.Paid),
                Count = group.Count(),
            })
            .OrderByDescending(room => room.Outstanding)
            .ThenBy(room => room.RoomCode)
            .ThenBy(room => room.RoomId)
            .Take(FinancialRules.TopRooms);
        var top = await (
            from room in rooms
            join property in context.Properties.AsNoTracking() on room.PropertyId equals property.Id
            orderby room.Outstanding descending, room.RoomCode, room.RoomId
            select new DebtRoomDto(
                room.PropertyId,
                property.Code.Value,
                room.RoomId,
                room.RoomCode,
                room.Outstanding,
                room.Count
            )
        ).ToListAsync(cancellationToken);

        return Result<DebtBreakdownDto>.Success(
            new(
                read.GeneratedAt,
                scope.IsGlobal ? [] : scope.PropertyIds,
                new(
                    overview.Count,
                    overview.Outstanding,
                    overview.Overdue,
                    overview.Outstanding - overview.Overdue
                ),
                new(overview.Days1To7, overview.Days8To30, overview.Over30Days),
                top
            )
        );
    }
}
