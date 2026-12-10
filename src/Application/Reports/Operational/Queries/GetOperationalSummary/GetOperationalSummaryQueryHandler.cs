using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Reports.Common;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Occupancies;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Reports.Operational.Queries.GetOperationalSummary;

public sealed class GetOperationalSummaryQueryHandler(
    IApplicationDbContext context,
    ICurrentAccess access,
    TimeProvider timeProvider
) : IRequestHandler<GetOperationalSummaryQuery, Result<OperationalSummaryDto>>
{
    public async Task<Result<OperationalSummaryDto>> Handle(
        GetOperationalSummaryQuery request,
        CancellationToken cancellationToken
    )
    {
        if (!ReportScope.Reaches(access.Scope))
        {
            return Result<OperationalSummaryDto>.Failure(ApplicationErrors.Forbidden());
        }
        var scope = ReportScope.Resolve(request.PropertyIds, access.Scope);
        if (scope.IsEmpty)
        {
            return Result<OperationalSummaryDto>.Success(
                new(timeProvider.GetUtcNow(), [], OperationalCounts.Empty.ToFigures(), [])
            );
        }

        await using var read = await ReportReadScope.BeginAsync(
            context,
            timeProvider,
            cancellationToken
        );
        var today = BusinessCalendar.Today(read.GeneratedAt);
        var lastEnding = OperationalRules.LastEndingSoonDate(today);

        var properties = await scope
            .Apply(context.Properties.AsNoTracking(), property => property.Id)
            .OrderBy(property => property.Code.NormalizedValue)
            .ThenBy(property => property.Id)
            .Select(property => new
            {
                property.Id,
                Code = property.Code.Value,
                property.Name,
            })
            .ToListAsync(cancellationToken);
        var rooms = await scope
            .Apply(context.Rooms.AsNoTracking(), room => room.PropertyId)
            .GroupBy(room => room.PropertyId)
            .Select(group => new
            {
                PropertyId = group.Key,
                Total = group.Count(),
                Available = group.Count(room => room.Status == RoomStatus.Available),
                Occupied = group.Count(room => room.Status == RoomStatus.Occupied),
                PendingMoveIn = group.Count(room => room.Status == RoomStatus.PendingMoveIn),
                Inactive = group.Count(room => room.Status == RoomStatus.Inactive),
            })
            .ToDictionaryAsync(row => row.PropertyId, cancellationToken);
        var contracts = await scope
            .Apply(context.Contracts.AsNoTracking(), contract => contract.PropertyId)
            .Where(contract => contract.Status == ContractStatus.Active)
            .GroupBy(contract => contract.PropertyId)
            .Select(group => new
            {
                PropertyId = group.Key,
                Active = group.Count(),
                EndingSoon = group.Count(contract =>
                    contract.PlannedEndDate >= today && contract.PlannedEndDate <= lastEnding
                ),
            })
            .ToDictionaryAsync(row => row.PropertyId, cancellationToken);
        var occupants = await (
            from occupancy in context.Occupancies.AsNoTracking()
            where occupancy.Status == OccupancyStatus.Active
            join contract in scope.Apply(
                context.Contracts.AsNoTracking(),
                contract => contract.PropertyId
            )
                on occupancy.ContractId equals contract.Id
            group occupancy by contract.PropertyId into byProperty
            select new { PropertyId = byProperty.Key, Count = byProperty.Count() }
        ).ToDictionaryAsync(row => row.PropertyId, row => row.Count, cancellationToken);

        var rows = properties
            .Select(property =>
            {
                rooms.TryGetValue(property.Id, out var room);
                contracts.TryGetValue(property.Id, out var contract);
                var counts = new OperationalCounts(
                    room?.Total ?? 0,
                    room?.Available ?? 0,
                    room?.Occupied ?? 0,
                    room?.PendingMoveIn ?? 0,
                    room?.Inactive ?? 0,
                    contract?.Active ?? 0,
                    contract?.EndingSoon ?? 0,
                    occupants.GetValueOrDefault(property.Id)
                );
                return (property, counts);
            })
            .ToList();
        return Result<OperationalSummaryDto>.Success(
            new(
                read.GeneratedAt,
                [.. rows.Select(row => row.property.Id)],
                OperationalCounts.Sum(rows.Select(row => row.counts)).ToFigures(),
                [
                    .. rows.Select(row => new OperationalPropertyDto(
                        row.property.Id,
                        row.property.Code,
                        row.property.Name,
                        row.counts.ToFigures()
                    )),
                ]
            )
        );
    }
}
