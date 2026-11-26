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
