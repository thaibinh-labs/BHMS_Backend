using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Auditing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Commands.UpdateProperty;

public sealed class UpdatePropertyCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IPropertyScopeResolver scopeResolver,
    IAuditService auditService,
    IMapper mapper,
    MutationExecutor mutations
) : IRequestHandler<UpdatePropertyCommand, Result<PropertyDto>>
{
    public Task<Result<PropertyDto>> Handle(
        UpdatePropertyCommand request,
        CancellationToken cancellationToken
    )
    {
        if (currentUser.Id is not { } actorId)
        {
            return Task.FromResult(
                Result<PropertyDto>.Failure(ApplicationErrors.Unauthenticated())
            );
        }
        var execution = new MutationExecution<Property, Result<PropertyDto>>(
            MutationProfile.Properties,
            MutateAsync,
            property => Result<PropertyDto>.Success(mapper.Map<PropertyDto>(property))
        )
        {
            PrepareDenialAsync = MutationAudit.PrepareDenialAsync,
        };
        return mutations.ExecuteAsync(execution, cancellationToken);

        async Task<Result<Property>> MutateAsync(MutationAttempt attempt, CancellationToken token)
        {
            MutationAudit.Capture(
                attempt,
                request,
                new AuditActorSnapshot(AuditActorKind.User, actorId, [], []),
                request.PropertyId,
                null
            );
            var access = await accessService.GetPropertyAccessAsync(
                actorId,
                request.PropertyId,
                token
            );
            if (access.IsFailure)
            {
                return Result<Property>.Failure(access.Error);
            }
            var actor = access.Value.ToAuditActor(actorId);
            attempt.AuditContext = attempt.AuditContext! with { Actor = actor };
            if (!actor.Capabilities.Contains(Capabilities.PropertyManage))
            {
                return Result<Property>.Failure(
                    ApplicationErrors.Forbidden(AuditReasonCode.MissingCapability)
                );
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
                        ResourceNames.Property,
                        request.PropertyId,
                        AuditReasonCode.TargetNotFound
                    )
                );
            }
            attempt.AuditContext = attempt.AuditContext! with { PropertyId = property.Id };
            // Unchanged input still has to satisfy the expected revision.
            if (property.Version != request.Version)
            {
                return attempt.RejectStaleRevision<Property>(
                    AuditReasonCode.PropertyConcurrencyConflict
                );
            }

            var before = new PropertyDetailsAuditSnapshot(
                property.Name,
                property.Address,
                property.Description
            );
            property.UpdateDetails(request.Name, request.Address, request.Description);
            var after = new PropertyDetailsAuditSnapshot(
                property.Name,
                property.Address,
                property.Description
            );
            context.SetOriginalPropertyVersion(property, request.Version);
            auditService.StageSucceeded(
                AuditEventFactory.Succeeded(
                    request.AuditOperation,
                    actor,
                    property.Id,
                    property.Id,
                    PropertyAuditEvents.Updated(before, after)
                )
            );
            return Result<Property>.Success(property);
        }
    }
}
