using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Auditing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.SetBuildingStatus;

public sealed class SetBuildingStatusCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    IMapper mapper,
    MutationExecutor mutations
) : IRequestHandler<SetBuildingStatusCommand, Result<BuildingDto>>
{
    public Task<Result<BuildingDto>> Handle(
        SetBuildingStatusCommand request,
        CancellationToken cancellationToken
    )
    {
        if (currentUser.Id is not { } actorId)
        {
            return Task.FromResult(
                Result<BuildingDto>.Failure(ApplicationErrors.Unauthenticated())
            );
        }
        var execution = new MutationExecution<Building, Result<BuildingDto>>(
            MutationProfile.Properties,
            MutateAsync,
            entity => Result<BuildingDto>.Success(mapper.Map<BuildingDto>(entity))
        )
        {
            PrepareDenialAsync = MutationAudit.PrepareDenialAsync,
        };
        return mutations.ExecuteAsync(execution, cancellationToken);

        async Task<Result<Building>> MutateAsync(MutationAttempt attempt, CancellationToken token)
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
                return Result<Building>.Failure(parents.Error);
            }
            var (property, building) = parents.Value;
            var actor = attempt.AuditContext!.Actor;
            if (building.Version != request.Version)
            {
                return attempt.RejectStaleRevision<Building>(
                    AuditReasonCode.BuildingConcurrencyConflict
                );
            }

            if (request.Reactivate && (property.Status != PropertyStatus.Active))
            {
                return Result<Building>.Failure(
                    ApplicationErrors.Lifecycle(
                        "The parent Property must be active.",
                        AuditReasonCode.HierarchyParentInactive
                    )
                );
            }

            if (
                !request.Reactivate
                && (
                    await context.Rooms.AnyAsync(
                        room =>
                            room.PropertyId == property.Id
                            && room.BuildingId == building.Id
                            && room.Status != RoomStatus.Inactive,
                        token
                    )
                    || await context.Floors.AnyAsync(
                        floor =>
                            floor.PropertyId == property.Id
                            && floor.BuildingId == building.Id
                            && floor.Status == PropertyStatus.Active,
                        token
                    )
                )
            )
            {
                return Result<Building>.Failure(
                    ApplicationErrors.Lifecycle(
                        "Active descendants prevent Building deactivation.",
                        AuditReasonCode.HierarchyActiveDescendants
                    )
                );
            }

            var beforeStatus = building.Status.ToCanonicalValue();
            var transition = request.Reactivate ? building.Reactivate() : building.Deactivate();
            if (transition != LifecycleTransitionOutcome.Succeeded)
            {
                return Result<Building>.Failure(
                    ApplicationErrors.Lifecycle(
                        "The Building cannot make the requested transition.",
                        AuditReasonCode.BuildingLifecycleConflict
                    )
                );
            }
            context.SetOriginalBuildingVersion(building, request.Version);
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
            return Result<Building>.Success(building);
        }
    }
}
