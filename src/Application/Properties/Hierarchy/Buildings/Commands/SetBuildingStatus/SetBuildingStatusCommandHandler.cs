using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Auditing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.SetBuildingStatus;

public sealed class SetBuildingStatusCommandHandler(
    IApplicationDbContext context,
    IAuditService auditService,
    IMapper mapper,
    ICurrentAccess access
) : IRequestHandler<SetBuildingStatusCommand, Result<BuildingDto>>
{
    public async Task<Result<BuildingDto>> Handle(
        SetBuildingStatusCommand request,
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
        var actor = access.AuditActor;
        if (building.Version != request.Version)
        {
            return Result<BuildingDto>.Failure(
                ApplicationErrors.Concurrency(
                    denialReason: AuditReasonCode.BuildingConcurrencyConflict
                )
            );
        }

        if (request.Reactivate && (property.Status != PropertyStatus.Active))
        {
            return Result<BuildingDto>.Failure(BuildingErrors.ParentInactive());
        }

        if (
            !request.Reactivate
            && await context.AnyActiveAsync(property.Id, building.Id, null, token)
        )
        {
            return Result<BuildingDto>.Failure(BuildingErrors.ActiveDescendants());
        }

        var beforeStatus = building.Status.ToCanonicalValue();
        var transition = request.Reactivate ? building.Reactivate() : building.Deactivate();
        if (transition != LifecycleTransitionOutcome.Succeeded)
        {
            return Result<BuildingDto>.Failure(BuildingErrors.InvalidTransition());
        }
        context.SetOriginalVersion(building, request.Version);
        var changes = BuildingAuditEvents.StatusChanged(
            beforeStatus,
            building.Status.ToCanonicalValue()
        );
        auditService.StageSucceeded(
            AuditEventFactory.Succeeded(
                request.AuditOperation,
                actor,
                building.Id,
                property.Id,
                changes,
                businessReason: request.Reason.Trim(),
                resourceReference: building.Code.Value
            )
        );
        // Saved here so the response carries the new version.
        await context.SaveChangesAsync(token);
        return Result<BuildingDto>.Success(mapper.Map<BuildingDto>(building));
    }
}
