using System.Reflection;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Common.Behaviours;

public sealed class AuthorizationBehaviour<TRequest, TResponse>(
    IUser user,
    IAccessReader accessService,
    IAuditService auditService,
    CurrentAccess currentAccess
) : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
    where TResponse : IApplicationResult<TResponse>
{
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken
    )
    {
        // Deny by default: every request needs a signed-in user, with or without capabilities.
        if (user.Id is not { } userId)
        {
            return TResponse.Failure(ApplicationErrors.Unauthenticated());
        }
        currentAccess.SetUser(userId);

        var attributes = request.GetType().GetCustomAttributes<AuthorizeAttribute>().ToArray();

        AuditActorSnapshot? actor = null;
        foreach (var attribute in attributes)
        {
            if (!CapabilityCatalog.IsKnown(attribute.Capability))
            {
                return TResponse.Failure(ApplicationErrors.Forbidden());
            }

            bool hasCapability;
            Guid? propertyId = null;
            if (attribute.Scope == AuthorizationScope.Property)
            {
                if (request is not IPropertyRequest propertyRequest)
                {
                    return TResponse.Failure(ApplicationErrors.Forbidden());
                }

                propertyId = propertyRequest.PropertyId;
                var access = await accessService.GetPropertyAccessAsync(
                    userId,
                    propertyId.Value,
                    cancellationToken
                );
                if (access.IsFailure)
                {
                    if (
                        access.Error.Kind == ApplicationErrorKind.NotFound
                        && request is IAuditedRequest hidden
                    )
                    {
                        var deniedActor = await accessService.GetAccessSnapshotAsync(
                            userId,
                            cancellationToken
                        );
                        await WriteDeniedAsync(
                            hidden,
                            deniedActor,
                            propertyId,
                            AuditReasonCode.TargetNotFound,
                            cancellationToken
                        );
                    }
                    return TResponse.Failure(access.Error);
                }
                currentAccess.SetProperty(access.Value);
                actor = currentAccess.AuditActor;
                hasCapability =
                    access.Value.EffectiveCapabilities.Contains(attribute.Capability)
                    && (
                        request is not IConditionalPropertyCapabilities conditional
                        || conditional.RequiredPropertyCapabilities.All(
                            access.Value.EffectiveCapabilities.Contains
                        )
                    );
            }
            else if (attribute.Scope == AuthorizationScope.PropertyCollection)
            {
                // The handler applies this scope before filtering and paging.
                currentAccess.SetScope(
                    await accessService.GetPropertyScopeAsync(
                        userId,
                        attribute.Capability,
                        cancellationToken
                    )
                );
                hasCapability = true;
            }
            else if (request is IAuditedRequest)
            {
                // A Property snapshot can never establish global authority.
                actor = await accessService.GetAccessSnapshotAsync(userId, cancellationToken);
                currentAccess.SetAuditActor(actor);
                hasCapability = actor.Capabilities.Contains(attribute.Capability);
            }
            else
            {
                hasCapability = await accessService.HasCapabilityAsync(
                    userId,
                    attribute.Capability,
                    cancellationToken
                );
            }

            if (!hasCapability)
            {
                if (request is IAuditedRequest denied)
                {
                    await WriteDeniedAsync(
                        denied,
                        actor!,
                        propertyId ?? denied.AuditPropertyId,
                        AuditReasonCode.MissingCapability,
                        cancellationToken
                    );
                }

                return TResponse.Failure(ApplicationErrors.Forbidden());
            }
        }
        if (request is IAuditedRequest && !currentAccess.HasAuditActor)
        {
            currentAccess.SetAuditActor(
                await accessService.GetAccessSnapshotAsync(userId, cancellationToken)
            );
        }
        return await next(cancellationToken);
    }

    private Task WriteDeniedAsync(
        IAuditedRequest request,
        AuditActorSnapshot actor,
        Guid? propertyId,
        string reason,
        CancellationToken cancellationToken
    ) =>
        auditService.WriteDeniedAsync(
            AuditEventFactory.Denied(
                request.AuditOperation,
                actor,
                request.AuditResourceId,
                propertyId,
                reason,
                workflowReference: request.AuditWorkflowReference
            ),
            cancellationToken
        );
}
