using AutoMapper;
using AutoMapper.QueryableExtensions;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Queries.GetBuilding;

public sealed class GetBuildingQueryHandler(IApplicationDbContext context, IMapper mapper)
    : IRequestHandler<GetBuildingQuery, BuildingDto>
{
    public async Task<BuildingDto> Handle(GetBuildingQuery request, CancellationToken cancellationToken)
    {
        return await context.Buildings.AsNoTracking()
            .Where(building => building.PropertyId == request.PropertyId && building.Id == request.BuildingId)
            .ProjectTo<BuildingDto>(mapper.ConfigurationProvider)
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException("Building", request.BuildingId.ToString("D"));
    }
}
