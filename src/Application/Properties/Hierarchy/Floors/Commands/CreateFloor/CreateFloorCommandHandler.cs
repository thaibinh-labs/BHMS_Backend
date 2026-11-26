using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Auditing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.CreateFloor;

public sealed class CreateFloorCommandHandler(
    IApplicationDbContext context,
    IAuditService auditService,
    IMapper mapper,
    ICurrentAccess access
) : IRequestHandler<CreateFloorCommand, Result<FloorDto>>
{
    public async Task<Result<FloorDto>> Handle(CreateFloorCommand request, CancellationToken token)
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
        var actor = access.AuditActor;
        if (property.Status != PropertyStatus.Active || building.Status != PropertyStatus.Active)
        {
            return Result<FloorDto>.Failure(FloorErrors.ParentsInactive());
        }

        var floor = Floor.Create(
            property.Id,
            building.Id,
            request.Code,
            request.Name,
            request.DisplayOrder
        );
        context.Floors.Add(floor);
        var changes = FloorAuditEvents.Created(floor.Code.Value, floor.Status.ToCanonicalValue());
        auditService.StageSucceeded(
            AuditEventFactory.Succeeded(
                request.AuditOperation,
                actor,
                floor.Id,
                property.Id,
                changes
            )
        );
        // Saved here so the response carries the new version.
        await context.SaveChangesAsync(token);
        return Result<FloorDto>.Success(mapper.Map<FloorDto>(floor));
    }
}
