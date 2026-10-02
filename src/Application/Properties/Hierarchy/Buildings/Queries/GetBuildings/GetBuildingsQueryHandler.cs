using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Queries.GetBuildings;

public sealed class GetBuildingsQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetBuildingsQuery, HierarchyPage<BuildingDto>>
{
    public async Task<HierarchyPage<BuildingDto>> Handle(GetBuildingsQuery request, CancellationToken cancellationToken)
    {
        var query = context.Buildings.AsNoTracking().Where(building => building.PropertyId == request.PropertyId);
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var search = request.Search.Trim().ToUpperInvariant();
            query = query.Where(building => building.NormalizedCode.Contains(search) || building.Name.ToUpper().Contains(search));
        }
        if (request.Status is not null)
        {
            var status = PropertyStatusExtensions.FromCanonicalValue(request.Status);
            query = query.Where(building => building.Status == status);
        }
        var count = await query.CountAsync(cancellationToken);
        var items = await query.OrderBy(building => building.NormalizedCode).ThenBy(building => building.Id)
            .Skip((request.Page - 1) * request.PageSize).Take(request.PageSize)
            .Select(building => new BuildingDto(building.Id, building.PropertyId, building.Code.Value,
                building.Name, building.Status.ToCanonicalValue(), building.Version))
            .ToListAsync(cancellationToken);
        return new HierarchyPage<BuildingDto>(items, count, request.Page, request.PageSize);
    }
}
