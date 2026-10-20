using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Auditing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.UpdateFloor;

public sealed class UpdateFloorCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    IMapper mapper,
    MutationExecutor mutations
) : IRequestHandler<UpdateFloorCommand, Result<FloorDto>>
{
    public Task<Result<FloorDto>> Handle(
        UpdateFloorCommand request,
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
                property.Status != PropertyStatus.Active
                || building.Status != PropertyStatus.Active
            )
            {
                return Result<Floor>.Failure(
                    ApplicationErrors.Lifecycle(
                        "The parent Property and Building must be active.",
                        AuditReasonCode.HierarchyParentInactive
                    )
                );
            }

            var before = new FloorDetailsAuditSnapshot(floor.Name, floor.DisplayOrder);
            floor.UpdateDetails(request.Name, request.DisplayOrder);
            var after = new FloorDetailsAuditSnapshot(floor.Name, floor.DisplayOrder);
            var changes = FloorAuditEvents.Updated(before, after);
            context.SetOriginalFloorVersion(floor, request.Version);
            auditService.StageSucceeded(
                AuditEventFactory.Succeeded(
                    request.AuditOperation,
                    actor,
                    floor.Id,
                    property.Id,
                    changes
                )
            );
            return Result<Floor>.Success(floor);
        }
    }
}
