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

    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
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

                var hasCapability = request is IAuditedRequest
                    ? (actor ??= await _accessService.GetAccessSnapshotAsync(
                        userId.Value,
                        cancellationToken)).Capabilities.Contains(attribute.Capability)
                    : await _accessService.HasCapabilityAsync(
                        userId.Value,
                        attribute.Capability,
                        cancellationToken);
                if (!hasCapability)
                {
                    if (request is IAuditedRequest auditedRequest)
                    {
                        var deniedEvent = new AuditEventDraft(
                            actor!,
                            auditedRequest.AuditAction,
                            attribute.Capability,
                            auditedRequest.AuditResourceType,
                            auditedRequest.AuditResourceId,
                            auditedRequest.AuditPropertyId,
                            auditedRequest.AuditWorkflowReference,
                            Array.Empty<AuditFieldChange>(),
                            AuditReasonCode.MissingCapability);
                        await _auditService.WriteDeniedAsync(deniedEvent, cancellationToken);
                    }

                    throw new ForbiddenAccessException();
                }
            }
        }

        // User is authorized / authorization not required
        return await next();
    }
}
