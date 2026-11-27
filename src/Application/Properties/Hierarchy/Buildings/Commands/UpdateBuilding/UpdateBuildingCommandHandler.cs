using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Auditing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.UpdateBuilding;

public sealed class UpdateBuildingCommandHandler(
    IApplicationDbContext context,
    IAuditScope audit,
    IMapper mapper
) : IRequestHandler<UpdateBuildingCommand, Result<BuildingDto>>
{
    public async Task<Result<BuildingDto>> Handle(
        UpdateBuildingCommand request,
        CancellationToken token
    )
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
            return Result<BuildingDto>.Failure(found.Error);
        }
        var building = found.Value;
        if (building.Version != request.Version)
        {
            return Result<BuildingDto>.Failure(
                ApplicationErrors.Concurrency(
                    denialReason: AuditReasonCode.BuildingConcurrencyConflict
                )
            );
        }

        if (property.Status != PropertyStatus.Active)
        {
            return Result<BuildingDto>.Failure(BuildingErrors.ParentInactive());
        }

        var beforeName = building.Name;
        building.UpdateDetails(request.Name);
        var changes = BuildingAuditEvents.Updated(beforeName, building.Name);
        context.SetOriginalVersion(building, request.Version);
        audit.Change(changes);
        // Saved here so the response carries the new version.
        await context.SaveChangesAsync(token);
        return Result<BuildingDto>.Success(mapper.Map<BuildingDto>(building));
    }
}
