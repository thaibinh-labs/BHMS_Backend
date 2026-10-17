using AutoMapper;
using AutoMapper.QueryableExtensions;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;

namespace BHMS_Backend.Application.Properties.Hierarchy.Floors.Queries.GetFloor;

public sealed class GetFloorQueryHandler(IApplicationDbContext context, IMapper mapper)
    : IRequestHandler<GetFloorQuery, FloorDto>
{
    public async Task<FloorDto> Handle(GetFloorQuery request, CancellationToken cancellationToken)
    {
        return await context.Floors.AsNoTracking()
            .Where(floor => floor.PropertyId == request.PropertyId && floor.BuildingId == request.BuildingId && floor.Id == request.FloorId)
            .ProjectTo<FloorDto>(mapper.ConfigurationProvider)
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException("Floor", request.FloorId.ToString("D"));
    }
}
