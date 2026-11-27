using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Auditing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.CreateBuilding;

public sealed class CreateBuildingCommandHandler(
    IApplicationDbContext context,
    IAuditScope audit,
    IMapper mapper
) : IRequestHandler<CreateBuildingCommand, Result<BuildingDto>>
{
    public async Task<Result<BuildingDto>> Handle(
        CreateBuildingCommand request,
        CancellationToken token
    )
    {
        var property = await context.Properties.SingleAsync(
            candidate => candidate.Id == request.PropertyId,
            token
        );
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
        audit.Resource(building.Id);
        audit.Change(changes);
        // Saved here so the response carries the new version.
        await context.SaveChangesAsync(token);
        return Result<BuildingDto>.Success(mapper.Map<BuildingDto>(building));
    }
}
