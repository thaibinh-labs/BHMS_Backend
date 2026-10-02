using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Floors.Queries.GetFloor;

public sealed class GetFloorQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetFloorQuery, FloorDto>
{
    public async Task<FloorDto> Handle(GetFloorQuery request, CancellationToken cancellationToken)
    {
        return await context.Floors.AsNoTracking()
            .Where(floor => floor.PropertyId == request.PropertyId && floor.BuildingId == request.BuildingId && floor.Id == request.FloorId)
            .Select(floor => new FloorDto(floor.Id, floor.PropertyId, floor.BuildingId, floor.Code.Value,
                floor.Name, floor.DisplayOrder, floor.Status.ToCanonicalValue(), floor.Version))
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException("Floor", request.FloorId.ToString("D"));
    }
}
