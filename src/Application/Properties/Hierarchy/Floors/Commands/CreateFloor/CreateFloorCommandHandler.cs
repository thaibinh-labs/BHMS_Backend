using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Auditing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.CreateFloor;

public sealed class CreateFloorCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    IDatabaseExceptionClassifier databaseExceptionClassifier,
    IMapper mapper
) : IRequestHandler<CreateFloorCommand, Result<FloorDto>>
{
    public async Task<Result<FloorDto>> Handle(
        CreateFloorCommand request,
        CancellationToken cancellationToken
    )
    {
        if (currentUser.Id is not { } actorId)
        {
            return Result<FloorDto>.Failure(ApplicationErrors.Unauthenticated());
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

            var building = await context.Buildings.SingleOrDefaultAsync(
                candidate =>
                    candidate.Id == request.BuildingId && candidate.PropertyId == property.Id,
                cancellationToken
            );
            if (building is null)
            {
                return await RejectAsync(
                    ApplicationErrors.NotFound(
                        "Building",
                        request.BuildingId,
                        AuditReasonCode.TargetNotFound
                    )
                );
            }

            if (
                property.Status != PropertyStatus.Active
                || building.Status != PropertyStatus.Active
            )
            {
                return await RejectAsync(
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
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Result<FloorDto>.Success(mapper.Map<FloorDto>(floor));
        }
        catch (Exception exception)
            when (!failureHandlingStarted
                && databaseExceptionClassifier.IsUniqueConstraintViolation(
                    exception,
                    DatabaseConstraintNames.FloorNormalizedCodeUnique
                )
            )
        {
            failureHandlingStarted = true;
            return await PropertyMutationRejection.RejectAsync<FloorDto>(
                context,
                transaction,
                auditService,
                ApplicationErrors.Duplicate(
                    "A Floor with the same code already exists in this Building."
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

        Task<Result<FloorDto>> RejectAsync(ApplicationError error)
        {
            // Independent audit failures must not be reclassified by the business database catches.
            failureHandlingStarted = true;
            return HierarchyDenial.RejectAsync<FloorDto>(
                context,
                transaction,
                auditService,
                actor,
                request,
                error,
                cancellationToken
            );
        }

        async Task<Result<FloorDto>> ConcurrencyAsync()
        {
            failureHandlingStarted = true;
            return await PropertyMutationRejection.RejectAsync<FloorDto>(
                context,
                transaction,
                auditService,
                PropertyErrors.Concurrency("The hierarchy changed. Reload and retry."),
                cancellationToken
            );
        }
    }
}
