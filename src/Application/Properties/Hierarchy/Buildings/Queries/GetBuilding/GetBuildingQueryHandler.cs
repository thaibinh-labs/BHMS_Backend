using AutoMapper;
using AutoMapper.QueryableExtensions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Queries.GetBuilding;

public sealed class GetBuildingQueryHandler(IApplicationDbContext context, IMapper mapper)
    : IRequestHandler<GetBuildingQuery, Result<BuildingDto>>
{
    public async Task<Result<BuildingDto>> Handle(
        GetBuildingQuery request,
        CancellationToken cancellationToken
    )
    {
        var item = await context
            .Buildings.AsNoTracking()
            .Where(building =>
                building.PropertyId == request.PropertyId && building.Id == request.BuildingId
            )
            .ProjectTo<BuildingDto>(mapper.ConfigurationProvider)
            .SingleOrDefaultAsync(cancellationToken);

        return item is null
            ? Result<BuildingDto>.Failure(
                ApplicationErrors.NotFound(ResourceNames.Building, request.BuildingId)
            )
            : Result<BuildingDto>.Success(item);
    }
}
