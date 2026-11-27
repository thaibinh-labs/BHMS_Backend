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
    AuditRecorder recorder,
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
        var audited = recorder.IsAudited(request) || request is IAuditedRequest;

        var attributes = request.GetType().GetCustomAttributes<AuthorizeAttribute>().ToArray();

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
                    if (access.Error.Kind == ApplicationErrorKind.NotFound && audited)
                    {
                        currentAccess.SetAuditActor(
                            await accessService.GetAccessSnapshotAsync(userId, cancellationToken)
                        );
                        await WriteDeniedAsync(
                            request,
                            propertyId,
                            AuditReasonCode.TargetNotFound,
                            cancellationToken
                        );
                    }
                    return TResponse.Failure(access.Error);
                }
                currentAccess.SetProperty(access.Value);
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
            else if (audited)
            {
                // A Property snapshot can never establish global authority.
                var actor = await accessService.GetAccessSnapshotAsync(userId, cancellationToken);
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
                if (audited)
                {
                    await WriteDeniedAsync(
                        request,
                        propertyId,
                        AuditReasonCode.MissingCapability,
                        cancellationToken
                    );
                }

                return TResponse.Failure(ApplicationErrors.Forbidden());
            }
        }
        if (audited && !currentAccess.HasAuditActor)
        {
            currentAccess.SetAuditActor(
                await accessService.GetAccessSnapshotAsync(userId, cancellationToken)
            );
        }
        return await next(cancellationToken);
    }

    // The actor is the request's audit actor, read before the denial.
    private Task WriteDeniedAsync(
        TRequest request,
        Guid? propertyId,
        string reason,
        CancellationToken cancellationToken
    ) =>
        request is IAuditedRequest legacy
            ? auditService.WriteDeniedAsync(
                AuditEventFactory.Denied(
                    legacy.AuditOperation,
                    currentAccess.AuditActor,
                    legacy.AuditResourceId,
                    propertyId ?? legacy.AuditPropertyId,
                    reason,
                    workflowReference: legacy.AuditWorkflowReference
                ),
                cancellationToken
            )
            : recorder.Denied(request, reason, cancellationToken);
}
