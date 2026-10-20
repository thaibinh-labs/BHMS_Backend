using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Auditing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.CreateBuilding;

public sealed class CreateBuildingCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    IDatabaseExceptionClassifier databaseExceptionClassifier,
    IMapper mapper,
    MutationExecutor mutations
) : IRequestHandler<CreateBuildingCommand, Result<BuildingDto>>
{
    public Task<Result<BuildingDto>> Handle(
        CreateBuildingCommand request,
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
            TranslateConstraint = exception =>
                databaseExceptionClassifier.IsUniqueConstraintViolation(
                    exception,
                    DatabaseConstraintNames.BuildingNormalizedCodeUnique
                )
                    ? ApplicationErrors.Duplicate(
                        "A Building with the same code already exists in this Property.",
                        AuditReasonCode.BuildingDuplicateCode
                    )
                    : null,
        };
        return mutations.ExecuteAsync(execution, cancellationToken);

        async Task<Result<Building>> MutateAsync(MutationAttempt attempt, CancellationToken token)
        {
            var parents = await HierarchyMutationAccess.LoadPropertyAsync(
                context,
                accessService,
                attempt,
                actorId,
                request,
                request.PropertyId,
                token
            );
            if (parents.IsFailure)
            {
                return Result<Building>.Failure(parents.Error);
            }
            var property = parents.Value;
            var actor = attempt.AuditContext!.Actor;
            if (property.Status != PropertyStatus.Active)
            {
                return Result<Building>.Failure(
                    ApplicationErrors.Lifecycle(
                        "The parent Property must be active.",
                        AuditReasonCode.HierarchyParentInactive
                    )
                );
            }

            var building = Building.Create(property.Id, request.Code, request.Name);
            context.Buildings.Add(building);
            var changes = BuildingAuditEvents.Created(building.Code.Value, "active");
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
