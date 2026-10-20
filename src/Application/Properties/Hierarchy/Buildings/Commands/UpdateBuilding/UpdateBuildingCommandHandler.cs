using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Auditing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.UpdateBuilding;

public sealed class UpdateBuildingCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    IMapper mapper,
    MutationExecutor mutations
) : IRequestHandler<UpdateBuildingCommand, Result<BuildingDto>>
{
    public Task<Result<BuildingDto>> Handle(
        UpdateBuildingCommand request,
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

            if (property.Status != PropertyStatus.Active)
            {
                return Result<Building>.Failure(
                    ApplicationErrors.Lifecycle(
                        "The parent Property must be active.",
                        AuditReasonCode.HierarchyParentInactive
                    )
                );
            }

            var beforeName = building.Name;
            building.UpdateDetails(request.Name);
            var changes = BuildingAuditEvents.Updated(beforeName, building.Name);
            context.SetOriginalBuildingVersion(building, request.Version);
            auditService.StageSucceeded(
                AuditEventFactory.Succeeded(
                    request.AuditOperation,
                    actor,
                    building.Id,
                    property.Id,
                    changes
                )
            );
            return Result<Building>.Success(building);
        }
    }
}
