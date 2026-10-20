using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Auditing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.SetFloorStatus;

public sealed class SetFloorStatusCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    IMapper mapper,
    MutationExecutor mutations
) : IRequestHandler<SetFloorStatusCommand, Result<FloorDto>>
{
    public Task<Result<FloorDto>> Handle(
        SetFloorStatusCommand request,
        CancellationToken cancellationToken
    )
    {
        if (currentUser.Id is not { } actorId)
        {
            return Task.FromResult(Result<FloorDto>.Failure(ApplicationErrors.Unauthenticated()));
        }
        var execution = new MutationExecution<Floor, Result<FloorDto>>(
            MutationProfile.Properties,
            MutateAsync,
            entity => Result<FloorDto>.Success(mapper.Map<FloorDto>(entity))
        )
        {
            PrepareDenialAsync = MutationAudit.PrepareDenialAsync,
        };
        return mutations.ExecuteAsync(execution, cancellationToken);

        async Task<Result<Floor>> MutateAsync(MutationAttempt attempt, CancellationToken token)
        {
            var parents = await HierarchyMutationAccess.LoadBuildingAsync(
                context,
                accessService,
                attempt,
                actorId,
                request,
                request.PropertyId,
                request.BuildingId,
                token
            );
            if (parents.IsFailure)
            {
                return Result<Floor>.Failure(parents.Error);
            }
            var (property, building) = parents.Value;
            var actor = attempt.AuditContext!.Actor;
            var floor = await context.Floors.SingleOrDefaultAsync(
                candidate =>
                    candidate.Id == request.FloorId
                    && candidate.PropertyId == property.Id
                    && candidate.BuildingId == building.Id,
                token
            );
            if (floor is null)
            {
                return Result<Floor>.Failure(
                    ApplicationErrors.NotFound(
                        "Floor",
                        request.FloorId,
                        AuditReasonCode.TargetNotFound
                    )
                );
            }
            if (floor.Version != request.Version)
            {
                return attempt.RejectStaleRevision<Floor>(AuditReasonCode.FloorConcurrencyConflict);
            }

            if (
                request.Reactivate
                && (
                    property.Status != PropertyStatus.Active
                    || building.Status != PropertyStatus.Active
                )
            )
            {
                return Result<Floor>.Failure(
                    ApplicationErrors.Lifecycle(
                        "The parent Property and Building must be active.",
                        AuditReasonCode.HierarchyParentInactive
                    )
                );
            }

            if (
                !request.Reactivate
                && await context.Rooms.AnyAsync(
                    room =>
                        room.PropertyId == property.Id
                        && room.BuildingId == building.Id
                        && room.FloorId == floor.Id
                        && room.Status != RoomStatus.Inactive,
                    token
                )
            )
            {
                return Result<Floor>.Failure(
                    ApplicationErrors.Lifecycle(
                        "Active Rooms prevent Floor deactivation.",
                        AuditReasonCode.HierarchyActiveDescendants
                    )
                );
            }

            var beforeStatus = floor.Status.ToCanonicalValue();
            var transition = request.Reactivate ? floor.Reactivate() : floor.Deactivate();
            if (transition != LifecycleTransitionOutcome.Succeeded)
            {
                return Result<Floor>.Failure(
                    ApplicationErrors.Lifecycle(
                        "The Floor cannot make the requested transition.",
                        AuditReasonCode.FloorLifecycleConflict
                    )
                );
            }
            context.SetOriginalFloorVersion(floor, request.Version);
            var changes = FloorAuditEvents.StatusChanged(
                beforeStatus,
                floor.Status.ToCanonicalValue()
            );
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
            return Result<Floor>.Success(floor);
        }
    }
}
