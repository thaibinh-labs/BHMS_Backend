using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.UpdateFloor;

public sealed class UpdateFloorCommandHandler(IApplicationDbContext context, IMapper mapper)
    : IRequestHandler<UpdateFloorCommand, Result<FloorDto>>
{
    public async Task<Result<FloorDto>> Handle(UpdateFloorCommand request, CancellationToken token)
    {
        var property = await context.Properties.SingleAsync(
            candidate => candidate.Id == request.PropertyId,
            token
        );
        var found = await context.Buildings.FindInPropertyAsync(
            request.PropertyId,
            request.BuildingId,
            token
        );
        if (found.IsFailure)
        {
            return Result<FloorDto>.Failure(found.Error);
        }
        var building = found.Value;
        var loaded = await context.Floors.FindInPropertyAsync(
            property.Id,
            building.Id,
            request.FloorId,
            token
        );
        if (loaded.IsFailure)
        {
            return Result<FloorDto>.Failure(loaded.Error);
        }
        var floor = loaded.Value;
        if (floor.Version != request.Version)
        {
            return Result<FloorDto>.Failure(
                ApplicationErrors.Concurrency(
                    denialReason: AuditReasonCode.FloorConcurrencyConflict
                )
            );
        }

        if (property.Status != PropertyStatus.Active || building.Status != PropertyStatus.Active)
        {
            return Result<FloorDto>.Failure(FloorErrors.ParentsInactive());
        }

        floor.UpdateDetails(request.Name, request.DisplayOrder);
        context.SetOriginalVersion(floor, request.Version);
        // Saved here so the response carries the new version.
        await context.SaveChangesAsync(token);
        return Result<FloorDto>.Success(mapper.Map<FloorDto>(floor));
    }
}
