using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Auditing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.CreateFloor;

public sealed class CreateFloorCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    IDatabaseExceptionClassifier databaseExceptionClassifier,
    IMapper mapper,
    MutationExecutor mutations
) : IRequestHandler<CreateFloorCommand, Result<FloorDto>>
{
    public Task<Result<FloorDto>> Handle(
        CreateFloorCommand request,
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
            TranslateConstraint = exception =>
                databaseExceptionClassifier.IsUniqueConstraintViolation(
                    exception,
                    DatabaseConstraintNames.FloorNormalizedCodeUnique
                )
                    ? ApplicationErrors.Duplicate(
                        "A Floor with the same code already exists in this Building.",
                        AuditReasonCode.FloorDuplicateCode
                    )
                    : null,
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

            var floor = Floor.Create(
                property.Id,
                building.Id,
                request.Code,
                request.Name,
                request.DisplayOrder
            );
            context.Floors.Add(floor);
            var changes = FloorAuditEvents.Created(floor.Code.Value, "active");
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
