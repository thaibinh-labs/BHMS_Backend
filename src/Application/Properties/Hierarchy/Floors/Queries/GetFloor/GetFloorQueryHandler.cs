using AutoMapper;
using AutoMapper.QueryableExtensions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Properties.Hierarchy.Floors.Queries.GetFloor;

public sealed class GetFloorQueryHandler(IApplicationDbContext context, IMapper mapper)
    : IRequestHandler<GetFloorQuery, Result<FloorDto>>
{
    public async Task<Result<FloorDto>> Handle(
        GetFloorQuery request,
        CancellationToken cancellationToken
    )
    {
        var item = await context
            .Floors.AsNoTracking()
            .Where(floor =>
                floor.PropertyId == request.PropertyId
                && floor.BuildingId == request.BuildingId
                && floor.Id == request.FloorId
            )
            .ProjectTo<FloorDto>(mapper.ConfigurationProvider)
            .SingleOrDefaultAsync(cancellationToken);

        return item is null
            ? Result<FloorDto>.Failure(
                ApplicationErrors.NotFound(ResourceNames.Floor, request.FloorId)
            )
            : Result<FloorDto>.Success(item);
    }
}
