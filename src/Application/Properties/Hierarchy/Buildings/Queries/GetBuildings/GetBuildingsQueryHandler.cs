using AutoMapper;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Queries.GetBuildings;

public sealed class GetBuildingsQueryHandler(IApplicationDbContext context, IMapper mapper)
    : IRequestHandler<GetBuildingsQuery, Result<PagedResult<BuildingDto>>>
{
    public async Task<Result<PagedResult<BuildingDto>>> Handle(
        GetBuildingsQuery request,
        CancellationToken cancellationToken
    )
    {
        var query = context
            .Buildings.AsNoTracking()
            .Where(building => building.PropertyId == request.PropertyId);
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var search = request.Search.Trim().ToUpperInvariant();
            query = query.Where(building =>
                building.NormalizedCode.Contains(search) || building.Name.ToUpper().Contains(search)
            );
        }
        if (request.Status is not null)
        {
            var status = PropertyStatusExtensions.FromCanonicalValue(request.Status);
            query = query.Where(building => building.Status == status);
        }
        return await query
            .OrderBy(building => building.NormalizedCode)
            .ThenBy(building => building.Id)
            .ToPagedResultAsync<Building, BuildingDto>(
                request,
                mapper.ConfigurationProvider,
                cancellationToken
            );
    }
}
