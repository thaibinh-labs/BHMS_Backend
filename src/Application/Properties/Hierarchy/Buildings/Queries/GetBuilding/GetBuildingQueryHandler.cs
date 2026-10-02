using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Queries.GetBuilding;

public sealed class GetBuildingQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetBuildingQuery, BuildingDto>
{
    public async Task<BuildingDto> Handle(GetBuildingQuery request, CancellationToken cancellationToken)
    {
        return await context.Buildings.AsNoTracking()
            .Where(building => building.PropertyId == request.PropertyId && building.Id == request.BuildingId)
            .Select(building => new BuildingDto(building.Id, building.PropertyId, building.Code.Value,
                building.Name, building.Status.ToCanonicalValue(), building.Version))
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException("Building", request.BuildingId.ToString("D"));
    }
}
