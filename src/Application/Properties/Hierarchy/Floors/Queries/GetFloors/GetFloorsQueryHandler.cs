using AutoMapper;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Floors.Queries.GetFloors;

public sealed class GetFloorsQueryHandler(IApplicationDbContext context, IMapper mapper)
    : IRequestHandler<GetFloorsQuery, Result<PagedResult<FloorDto>>>
{
    public async Task<Result<PagedResult<FloorDto>>> Handle(
        GetFloorsQuery request,
        CancellationToken cancellationToken
    )
    {
        if (
            !await context.Buildings.AnyAsync(
                building =>
                    building.Id == request.BuildingId && building.PropertyId == request.PropertyId,
                cancellationToken
            )
        )
        {
            return Result<PagedResult<FloorDto>>.Failure(
                ApplicationErrors.NotFound(ResourceNames.Building, request.BuildingId)
            );
        }
        var query = context
            .Floors.AsNoTracking()
            .Where(floor =>
                floor.PropertyId == request.PropertyId && floor.BuildingId == request.BuildingId
            );
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var search = request.Search.Trim().ToUpperInvariant();
            query = query.Where(floor =>
                floor.NormalizedCode.Contains(search) || floor.Name.ToUpper().Contains(search)
            );
        }
        if (request.Status is not null)
        {
            var status = PropertyStatusExtensions.FromCanonicalValue(request.Status);
            query = query.Where(floor => floor.Status == status);
        }
        return await query
            .OrderBy(floor => floor.NormalizedCode)
            .ThenBy(floor => floor.Id)
            .ToPagedResultAsync<Floor, FloorDto>(
                request,
                mapper.ConfigurationProvider,
                cancellationToken
            );
    }
}
