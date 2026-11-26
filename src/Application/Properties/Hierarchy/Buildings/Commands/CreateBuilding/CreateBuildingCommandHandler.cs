using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Auditing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.CreateBuilding;

public sealed class CreateBuildingCommandHandler(
    IApplicationDbContext context,
    IAuditService auditService,
    IMapper mapper,
    ICurrentAccess access
) : IRequestHandler<CreateBuildingCommand, Result<BuildingDto>>
{
    public async Task<Result<BuildingDto>> Handle(
        CreateBuildingCommand request,
        CancellationToken token
    )
    {
        var parents = await HierarchyQueries.LoadPropertyAsync(context, request.PropertyId, token);
        if (parents.IsFailure)
        {
            return Result<BuildingDto>.Failure(parents.Error);
        }
        var property = parents.Value;
        var actor = access.AuditActor;
        if (property.Status != PropertyStatus.Active)
        {
            return Result<BuildingDto>.Failure(BuildingErrors.ParentInactive());
        }

        var building = Building.Create(property.Id, request.Code, request.Name);
        context.Buildings.Add(building);
        var changes = BuildingAuditEvents.Created(
            building.Code.Value,
            building.Status.ToCanonicalValue()
        );
        auditService.StageSucceeded(
            AuditEventFactory.Succeeded(
                request.AuditOperation,
                actor,
                building.Id,
                property.Id,
                changes
            )
        );
        // Saved here so the response carries the new version.
        await context.SaveChangesAsync(token);
        return Result<BuildingDto>.Success(mapper.Map<BuildingDto>(building));
    }
}
