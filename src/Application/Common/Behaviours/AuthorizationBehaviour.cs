using System.Reflection;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Common.Auditing;

namespace BHMS_Backend.Application.Common.Behaviours;

public class AuthorizationBehaviour<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    private readonly IUser _user;
    private readonly IAccessService _accessService;
    private readonly IAuditService _auditService;

    public AuthorizationBehaviour(
        IUser user,
        IAccessService accessService,
        IAuditService auditService)
    {
        _user = user;
        _accessService = accessService;
        _auditService = auditService;
    }

    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        var authorizeAttributes = request.GetType().GetCustomAttributes<AuthorizeAttribute>();

        if (authorizeAttributes.Any())
        {
            // Must be authenticated user
            var userId = _user.Id;
            if (userId is null)
            {
                throw new UnauthorizedAccessException();
            }

            AuditActorSnapshot? actor = null;
            foreach (var attribute in authorizeAttributes)
            {
                if (!CapabilityCatalog.IsKnown(attribute.Capability))
                {
                    throw new ForbiddenAccessException();
                }

                bool hasCapability;
                Guid? propertyId = null;
                if (attribute.Scope == AuthorizationScope.Property)
                {
                    if (request is not IPropertyRequest propertyRequest) { throw new ForbiddenAccessException(); }
                    propertyId = propertyRequest.PropertyId;
                    try
                    {
                        var access = await _accessService.GetPropertyAccessAsync(userId.Value, propertyId.Value, cancellationToken);
                        actor = access.ToAuditActor(userId.Value);
                        hasCapability = access.EffectiveCapabilities.Contains(attribute.Capability);
                    }
                    catch (NotFoundException) when (request is IAuditedRequest)
                    {
                        var deniedRequest = (IAuditedRequest)request;
                        var deniedActor = await _accessService.GetAccessSnapshotAsync(userId.Value, cancellationToken);
                        await _auditService.WriteDeniedAsync(new AuditEventDraft(deniedActor, deniedRequest.AuditAction,
                            attribute.Capability, deniedRequest.AuditResourceType, deniedRequest.AuditResourceId, propertyId,
                            deniedRequest.AuditWorkflowReference, [], AuditReasonCode.TargetNotFound), cancellationToken);
                        throw;
                    }
                }
                else if (attribute.Scope == AuthorizationScope.PropertyCollection)
                {
                    // The collection handler applies capability-aware scope before count and paging.
                    hasCapability = true;
                }
                else
                {
                    if (request is IAuditedRequest)
                    {
                        // A property snapshot can never establish global authority.
                        actor = await _accessService.GetAccessSnapshotAsync(userId.Value, cancellationToken);
                        hasCapability = actor.Capabilities.Contains(attribute.Capability);
                    }
                    else
                    {
                        hasCapability = await _accessService.HasCapabilityAsync(userId.Value, attribute.Capability, cancellationToken);
                    }
                }

                if (!hasCapability)
                {
                    if (request is IAuditedRequest auditedRequest)
                    {
                        await _auditService.WriteDeniedAsync(new AuditEventDraft(
                            actor!,
                            auditedRequest.AuditAction,
                            attribute.Capability,
                            auditedRequest.AuditResourceType,
                            auditedRequest.AuditResourceId,
                            propertyId ?? auditedRequest.AuditPropertyId,
                            auditedRequest.AuditWorkflowReference,
                            Array.Empty<AuditFieldChange>(),
                            AuditReasonCode.MissingCapability), cancellationToken);
                    }

                    throw new ForbiddenAccessException();
                }
            }
        }

        // User is authorized / authorization not required
        return await next();
    }
}
