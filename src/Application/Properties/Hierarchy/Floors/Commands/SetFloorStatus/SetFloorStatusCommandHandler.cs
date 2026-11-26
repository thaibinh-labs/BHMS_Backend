using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Auditing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.SetFloorStatus;

public sealed class SetFloorStatusCommandHandler(
    IApplicationDbContext context,
    IAuditService auditService,
    IMapper mapper,
    ICurrentAccess access
) : IRequestHandler<SetFloorStatusCommand, Result<FloorDto>>
{
    public async Task<Result<FloorDto>> Handle(
        SetFloorStatusCommand request,
        CancellationToken token
    )
    {
        var parents = await HierarchyQueries.LoadBuildingAsync(
            context,
            request.PropertyId,
            request.BuildingId,
            token
        );
        if (parents.IsFailure)
        {
            return Result<FloorDto>.Failure(parents.Error);
        }
        var (property, building) = parents.Value;
        var actor = access.AuditActor;
        var floor = await context.Floors.SingleOrDefaultAsync(
            candidate =>
                candidate.Id == request.FloorId
                && candidate.PropertyId == property.Id
                && candidate.BuildingId == building.Id,
            token
        );
        if (floor is null)
        {
            return Result<FloorDto>.Failure(
                ApplicationErrors.NotFound(
                    ResourceNames.Floor,
                    request.FloorId,
                    AuditReasonCode.TargetNotFound
                )
            );
        }
        if (floor.Version != request.Version)
        {
            return Result<FloorDto>.Failure(
                ApplicationErrors.Concurrency(
                    denialReason: AuditReasonCode.FloorConcurrencyConflict
                )
            );
        }

        if (
            request.Reactivate
            && (
                property.Status != PropertyStatus.Active || building.Status != PropertyStatus.Active
            )
        )
        {
            return Result<FloorDto>.Failure(FloorErrors.ParentsInactive());
        }

        if (
            !request.Reactivate
            && await context.AnyActiveAsync(property.Id, building.Id, floor.Id, token)
        )
        {
            return Result<FloorDto>.Failure(FloorErrors.ActiveRooms());
        }

        var beforeStatus = floor.Status.ToCanonicalValue();
        var transition = request.Reactivate ? floor.Reactivate() : floor.Deactivate();
        if (transition != LifecycleTransitionOutcome.Succeeded)
        {
            return Result<FloorDto>.Failure(FloorErrors.InvalidTransition());
        }
        context.SetOriginalVersion(floor, request.Version);
        var changes = FloorAuditEvents.StatusChanged(beforeStatus, floor.Status.ToCanonicalValue());
        auditService.StageSucceeded(
            AuditEventFactory.Succeeded(
                request.AuditOperation,
                actor,
                floor.Id,
                property.Id,
                changes,
                businessReason: request.Reason.Trim(),
                resourceReference: floor.Code.Value
            )
        );
        // Saved here so the response carries the new version.
        await context.SaveChangesAsync(token);
        return Result<FloorDto>.Success(mapper.Map<FloorDto>(floor));
    }
}
