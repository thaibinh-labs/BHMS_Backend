using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Occupancies;

namespace BHMS_Backend.Application.Tenants.Queries.GetTenantOccupancies;

public sealed class GetTenantOccupanciesQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetTenantOccupanciesQuery, Result<IReadOnlyList<TenantOccupancyDto>>>
{
    public async Task<Result<IReadOnlyList<TenantOccupancyDto>>> Handle(
        GetTenantOccupanciesQuery request,
        CancellationToken cancellationToken
    )
    {
        var readable = await context
            .Tenants.AsNoTracking()
            .Where(TenantQueries.ActiveAt(request.PropertyId))
            .AnyAsync(tenant => tenant.Id == request.TenantId, cancellationToken);
        if (!readable)
        {
            return Result<IReadOnlyList<TenantOccupancyDto>>.Failure(
                ApplicationErrors.NotFound(ResourceNames.Tenant, request.TenantId)
            );
        }
        var rows = await (
            from stay in context.Occupancies.AsNoTracking()
            where stay.TenantId == request.TenantId
            join contract in context.Contracts.AsNoTracking() on stay.ContractId equals contract.Id
            where contract.PropertyId == request.PropertyId
            join room in context.Rooms.AsNoTracking() on contract.RoomId equals room.Id
            orderby stay.StartDate descending, stay.Id
            select new TenantOccupancyDto(
                stay.Id,
                contract.Id,
                contract.Code,
                room.Id,
                room.Code.Value,
                stay.Status.ToCanonicalValue(),
                stay.StartDate,
                stay.EndDate
            )
        ).ToListAsync(cancellationToken);
        return Result<IReadOnlyList<TenantOccupancyDto>>.Success(rows);
    }
}
