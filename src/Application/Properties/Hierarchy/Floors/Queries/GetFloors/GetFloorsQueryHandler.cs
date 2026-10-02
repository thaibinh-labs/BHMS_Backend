using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Floors.Queries.GetFloors;

public sealed class GetFloorsQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetFloorsQuery, HierarchyPage<FloorDto>>
{
    public async Task<HierarchyPage<FloorDto>> Handle(GetFloorsQuery request, CancellationToken cancellationToken)
    {
        if (!await context.Buildings.AnyAsync(building =>
            building.Id == request.BuildingId && building.PropertyId == request.PropertyId, cancellationToken))
        {
            throw new NotFoundException("Building", request.BuildingId.ToString("D"));
        }
        var query = context.Floors.AsNoTracking().Where(floor => floor.PropertyId == request.PropertyId && floor.BuildingId == request.BuildingId);
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var search = request.Search.Trim().ToUpperInvariant();
            query = query.Where(floor => floor.NormalizedCode.Contains(search) || floor.Name.ToUpper().Contains(search));
        }
        if (request.Status is not null)
        {
            var status = PropertyStatusExtensions.FromCanonicalValue(request.Status);
            query = query.Where(floor => floor.Status == status);
        }
        var count = await query.CountAsync(cancellationToken);
        var items = await query.OrderBy(floor => floor.NormalizedCode).ThenBy(floor => floor.Id)
            .Skip((request.Page - 1) * request.PageSize).Take(request.PageSize)
            .Select(floor => new FloorDto(floor.Id, floor.PropertyId, floor.BuildingId, floor.Code.Value,
                floor.Name, floor.DisplayOrder, floor.Status.ToCanonicalValue(), floor.Version))
            .ToListAsync(cancellationToken);
        return new HierarchyPage<FloorDto>(items, count, request.Page, request.PageSize);
    }
}
