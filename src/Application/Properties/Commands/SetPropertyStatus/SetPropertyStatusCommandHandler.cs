using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Auditing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Commands.SetPropertyStatus;

public sealed class SetPropertyStatusCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IPropertyScopeResolver scopeResolver,
    IAuditService auditService,
    IDatabaseExceptionClassifier databaseExceptionClassifier,
    IMapper mapper
) : IRequestHandler<SetPropertyStatusCommand, Result<PropertyStatusDto>>
{
    public async Task<Result<PropertyStatusDto>> Handle(
        SetPropertyStatusCommand request,
        CancellationToken cancellationToken
    )
    {
        if (currentUser.Id is not { } actorId)
        {
            return Result<PropertyStatusDto>.Failure(ApplicationErrors.Unauthenticated());
        }
        await using var transaction = await context.BeginSerializableTransactionAsync(
            cancellationToken
        );
        var failureHandlingStarted = false;
        try
        {
            var actor = await accessService.GetAccessSnapshotAsync(actorId, cancellationToken);
            if (
                !actor.Capabilities.Contains(Capabilities.PropertyCreate)
                || !await accessService.HasGlobalPropertyAccessAsync(actorId, cancellationToken)
            )
            {
                var reason = actor.Capabilities.Contains(Capabilities.PropertyCreate)
                    ? AuditReasonCode.GlobalPropertyScopeRequired
                    : AuditReasonCode.MissingCapability;
                return await RejectAsync(
                    ApplicationErrors.Forbidden(reason),
                    AuditEventFactory.Denied(
                        request.AuditOperation,
                        actor,
                        request.PropertyId,
                        null,
                        reason
                    )
                );
            }

            var scope = await scopeResolver.ResolveAsync(actorId, cancellationToken);
            var propertyIds = scope.PropertyIds.ToArray();
            var property = await context.Properties.SingleOrDefaultAsync(
                candidate =>
                    candidate.Id == request.PropertyId
                    && (scope.HasGlobalAccess || propertyIds.Contains(candidate.Id)),
                cancellationToken
            );
            if (property is null)
            {
                return await RejectAsync(
                    ApplicationErrors.NotFound(
                        "Property",
                        request.PropertyId,
                        AuditReasonCode.TargetNotFound
                    ),
                    AuditEventFactory.Denied(
                        request.AuditOperation,
                        actor,
                        request.PropertyId,
                        null,
                        AuditReasonCode.TargetNotFound
                    )
                );
            }

            var beforeStatus = property.Status.ToCanonicalValue();
            var descendantsBlock =
                !request.Reactivate
                && (
                    await context.Buildings.AnyAsync(
                        building =>
                            building.PropertyId == property.Id
                            && building.Status == PropertyStatus.Active,
                        cancellationToken
                    )
                    || await context.Floors.AnyAsync(
                        floor =>
                            floor.PropertyId == property.Id
                            && floor.Status == PropertyStatus.Active,
                        cancellationToken
                    )
                );
            var transition =
                descendantsBlock ? LifecycleTransitionOutcome.InvalidCurrentState
                : request.Reactivate ? property.Reactivate()
                : property.Deactivate();
            if (transition != LifecycleTransitionOutcome.Succeeded)
            {
                return await RejectAsync(
                    ApplicationErrors.Lifecycle(
                        "The Property cannot make the requested lifecycle transition.",
                        AuditReasonCode.PropertyLifecycleConflict
                    ),
                    AuditEventFactory.Denied(
                        request.AuditOperation,
                        actor,
                        property.Id,
                        property.Id,
                        AuditReasonCode.PropertyLifecycleConflict
                    )
                );
            }

            context.SetOriginalPropertyVersion(property, request.Version);
            auditService.StageSucceeded(
                AuditEventFactory.Succeeded(
                    request.AuditOperation,
                    actor,
                    property.Id,
                    property.Id,
                    PropertyAuditEvents.StatusChanged(
                        beforeStatus,
                        property.Status.ToCanonicalValue()
                    ),
                    businessReason: request.Reason.Trim(),
                    resourceReference: property.Code.Value
                )
            );
            try
            {
                await context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                return await ConcurrencyAsync(
                    "The Property changed after it was read. Reload and retry.",
                    scope
                );
            }
            return Result<PropertyStatusDto>.Success(mapper.Map<PropertyStatusDto>(property));
        }
        catch (Exception exception)
            when (!failureHandlingStarted
                && databaseExceptionClassifier.IsSerializationFailure(exception)
            )
        {
            return await ConcurrencyAsync("The hierarchy changed. Reload and retry.");
        }

        Task<Result<PropertyStatusDto>> RejectAsync(ApplicationError error, AuditEventDraft denial)
        {
            failureHandlingStarted = true;
            return PropertyMutationRejection.RejectAsync<PropertyStatusDto>(
                context,
                transaction,
                auditService,
                error,
                cancellationToken,
                denial
            );
        }

        async Task<Result<PropertyStatusDto>> ConcurrencyAsync(
            string message,
            PropertyScope? originalScope = null
        )
        {
            failureHandlingStarted = true;
            await PropertyMutationRejection.RollbackAsync(context, transaction, cancellationToken);
            var scope =
                originalScope
                ?? await accessService.GetPropertyScopeAsync(
                    actorId,
                    Capabilities.PropertyCreate,
                    cancellationToken
                );
            var propertyIds = scope.PropertyIds.ToArray();
            var currentVersion = await context
                .Properties.AsNoTracking()
                .Where(candidate =>
                    candidate.Id == request.PropertyId
                    && (scope.HasGlobalAccess || propertyIds.Contains(candidate.Id))
                )
                .Select(candidate => (uint?)candidate.Version)
                .SingleOrDefaultAsync(cancellationToken);
            return Result<PropertyStatusDto>.Failure(
                currentVersion is null
                    ? ApplicationErrors.NotFound("Property", request.PropertyId)
                    : PropertyErrors.Concurrency(message, currentVersion)
            );
        }
    }
}
