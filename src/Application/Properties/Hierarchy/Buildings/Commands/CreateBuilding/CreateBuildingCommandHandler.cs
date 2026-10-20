using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Auditing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.CreateBuilding;

public sealed class CreateBuildingCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    IDatabaseExceptionClassifier databaseExceptionClassifier,
    IMapper mapper
) : IRequestHandler<CreateBuildingCommand, Result<BuildingDto>>
{
    public async Task<Result<BuildingDto>> Handle(
        CreateBuildingCommand request,
        CancellationToken cancellationToken
    )
    {
        if (currentUser.Id is not { } actorId)
        {
            return Result<BuildingDto>.Failure(ApplicationErrors.Unauthenticated());
        }
        await using var transaction = await context.BeginSerializableTransactionAsync(
            cancellationToken
        );
        var actor = new AuditActorSnapshot(AuditActorKind.User, actorId, [], []);
        var failureHandlingStarted = false;

        try
        {
            var access = await accessService.GetPropertyAccessAsync(
                actorId,
                request.PropertyId,
                cancellationToken
            );
            if (access.IsFailure)
            {
                return await RejectAsync(access.Error);
            }
            actor = access.Value.ToAuditActor(actorId);
            if (!access.Value.EffectiveCapabilities.Contains(Capabilities.PropertyManage))
            {
                return await RejectAsync(
                    ApplicationErrors.Forbidden(AuditReasonCode.MissingCapability)
                );
            }

            var property = await context.Properties.SingleOrDefaultAsync(
                candidate => candidate.Id == request.PropertyId,
                cancellationToken
            );
            if (property is null)
            {
                return await RejectAsync(
                    ApplicationErrors.NotFound(
                        "Property",
                        request.PropertyId,
                        AuditReasonCode.TargetNotFound
                    )
                );
            }

            if (property.Status != PropertyStatus.Active)
            {
                return await RejectAsync(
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
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Result<BuildingDto>.Success(mapper.Map<BuildingDto>(building));
        }
        catch (Exception exception)
            when (!failureHandlingStarted
                && databaseExceptionClassifier.IsUniqueConstraintViolation(
                    exception,
                    DatabaseConstraintNames.BuildingNormalizedCodeUnique
                )
            )
        {
            failureHandlingStarted = true;
            return await PropertyMutationRejection.RejectAsync<BuildingDto>(
                context,
                transaction,
                auditService,
                ApplicationErrors.Duplicate(
                    "A Building with the same code already exists in this Property."
                ),
                cancellationToken
            );
        }
        catch (Exception exception)
            when (!failureHandlingStarted
                && (
                    exception is DbUpdateConcurrencyException
                    || databaseExceptionClassifier.IsSerializationFailure(exception)
                )
            )
        {
            return await ConcurrencyAsync();
        }

        Task<Result<BuildingDto>> RejectAsync(ApplicationError error)
        {
            // Independent audit failures must not be reclassified by the business database catches.
            failureHandlingStarted = true;
            return HierarchyDenial.RejectAsync<BuildingDto>(
                context,
                transaction,
                auditService,
                actor,
                request,
                error,
                cancellationToken
            );
        }

        async Task<Result<BuildingDto>> ConcurrencyAsync()
        {
            failureHandlingStarted = true;
            return await PropertyMutationRejection.RejectAsync<BuildingDto>(
                context,
                transaction,
                auditService,
                PropertyErrors.Concurrency("The hierarchy changed. Reload and retry."),
                cancellationToken
            );
        }
    }
}
