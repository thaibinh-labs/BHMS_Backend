using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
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
    IMapper mapper,
    MutationExecutor mutations
) : IRequestHandler<SetPropertyStatusCommand, Result<PropertyStatusDto>>
{
    public Task<Result<PropertyStatusDto>> Handle(
        SetPropertyStatusCommand request,
        CancellationToken cancellationToken
    )
    {
        if (currentUser.Id is not { } actorId)
        {
            return Task.FromResult(
                Result<PropertyStatusDto>.Failure(ApplicationErrors.Unauthenticated())
            );
        }
        var execution = new MutationExecution<Property, Result<PropertyStatusDto>>(
            MutationProfile.Properties,
            MutateAsync,
            property => Result<PropertyStatusDto>.Success(mapper.Map<PropertyStatusDto>(property))
        )
        {
            PrepareDenialAsync = MutationAudit.PrepareDenialAsync,
        };
        return mutations.ExecuteAsync(execution, cancellationToken);

        async Task<Result<Property>> MutateAsync(MutationAttempt attempt, CancellationToken token)
        {
            var actor = await accessService.GetAccessSnapshotAsync(actorId, token);
            MutationAudit.Capture(attempt, request, actor, request.PropertyId, null);
            if (
                !actor.Capabilities.Contains(Capabilities.PropertyCreate)
                || !await accessService.HasGlobalPropertyAccessAsync(actorId, token)
            )
            {
                var reason = actor.Capabilities.Contains(Capabilities.PropertyCreate)
                    ? AuditReasonCode.GlobalPropertyScopeRequired
                    : AuditReasonCode.MissingCapability;
                return Result<Property>.Failure(ApplicationErrors.Forbidden(reason));
            }

            var scope = await scopeResolver.ResolveAsync(actorId, token);
            var propertyIds = scope.PropertyIds.ToArray();
            var property = await context.Properties.SingleOrDefaultAsync(
                candidate =>
                    candidate.Id == request.PropertyId
                    && (scope.HasGlobalAccess || propertyIds.Contains(candidate.Id)),
                token
            );
            if (property is null)
            {
                return Result<Property>.Failure(
                    ApplicationErrors.NotFound(
                        "Property",
                        request.PropertyId,
                        AuditReasonCode.TargetNotFound
                    )
                );
            }

            attempt.AuditContext = attempt.AuditContext! with { PropertyId = property.Id };
            if (property.Version != request.Version)
            {
                return attempt.RejectStaleRevision<Property>(
                    AuditReasonCode.PropertyConcurrencyConflict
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
                        token
                    )
                    || await context.Rooms.AnyAsync(
                        room =>
                            room.PropertyId == property.Id && room.Status != RoomStatus.Inactive,
                        token
                    )
                    || await context.Floors.AnyAsync(
                        floor =>
                            floor.PropertyId == property.Id
                            && floor.Status == PropertyStatus.Active,
                        token
                    )
                );
            var transition =
                descendantsBlock ? LifecycleTransitionOutcome.InvalidCurrentState
                : request.Reactivate ? property.Reactivate()
                : property.Deactivate();
            if (transition != LifecycleTransitionOutcome.Succeeded)
            {
                return Result<Property>.Failure(
                    ApplicationErrors.Lifecycle(
                        "The Property cannot make the requested lifecycle transition.",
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
            return Result<Property>.Success(property);
        }
    }
}
