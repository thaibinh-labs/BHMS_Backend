using BHMS_Backend.Application.Access.Auditing;
using BHMS_Backend.Application.Audit.Visibility;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Audit;

public sealed class GetAuditDetailQueryHandler(
    IAuditReadStore store,
    AuditReadAccess readAccess,
    AuditReadProjector projector,
    AuditIdentityEnricher identities,
    AccessAuditReferenceEnricher references
) : IRequestHandler<GetAuditDetailQuery, Result<AuditDetailDto>>
{
    public async Task<Result<AuditDetailDto>> Handle(
        GetAuditDetailQuery request,
        CancellationToken cancellationToken
    )
    {
        var authorization = await readAccess.AuthorizeAsync(null, cancellationToken);
        if (authorization.IsFailure)
        {
            return Result<AuditDetailDto>.Failure(authorization.Error);
        }

        var reader = authorization.Value;
        var stored = await store.ReadDetailAsync(reader.Scope, request.EventId, cancellationToken);
        if (stored is null)
        {
            return Result<AuditDetailDto>.Failure(
                ApplicationErrors.NotFound(ResourceNames.AuditEvent, request.EventId)
            );
        }

        IReadOnlyCollection<string> capabilities = [];

        // Fields are masked by what the reader's role grants at the event's Property.
        if (!reader.Scope.HasGlobalAccess && stored.Event.PropertyId is { } propertyId)
        {
            capabilities = reader.Scope.CapabilitiesAt(propertyId);
            if (!capabilities.Contains(Capabilities.AuditRead))
            {
                return Result<AuditDetailDto>.Failure(
                    ApplicationErrors.NotFound(ResourceNames.AuditEvent, request.EventId)
                );
            }
        }

        var detail = projector.Detail(
            stored,
            new AuditReaderContext(
                reader.Scope.HasGlobalAccess,
                stored.Event.PropertyId,
                capabilities
            )
        );
        if (detail.IsFailure)
        {
            return detail;
        }

        var enriched = await identities.EnrichAsync(
            [detail.Value.Event],
            reader,
            cancellationToken
        );
        var currentReferences = await references.EnrichAsync(
            detail.Value,
            reader,
            cancellationToken
        );
        return Result<AuditDetailDto>.Success(
            detail.Value with
            {
                Event = enriched[0],
                References = currentReferences,
            }
        );
    }
}
