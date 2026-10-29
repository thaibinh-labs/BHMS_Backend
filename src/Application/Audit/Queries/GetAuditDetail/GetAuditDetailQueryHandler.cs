using BHMS_Backend.Application.Access.Auditing;
using BHMS_Backend.Application.Audit.Visibility;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Audit;

public sealed class GetAuditDetailQueryHandler(
    IAuditReadStore store,
    AuditReadAccess readAccess,
    IAccessService access,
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

        if (!reader.Scope.HasGlobalAccess && stored.Event.PropertyId is { } propertyId)
        {
            var accessOutcome = await access.GetPropertyAccessAsync(
                reader.ReaderId,
                propertyId,
                cancellationToken
            );
            if (accessOutcome.IsFailure)
            {
                return Result<AuditDetailDto>.Failure(accessOutcome.Error);
            }

            var propertyAccess = accessOutcome.Value;

            if (!propertyAccess.EffectiveCapabilities.Contains(Capabilities.AuditRead))
            {
                return Result<AuditDetailDto>.Failure(
                    ApplicationErrors.NotFound(ResourceNames.AuditEvent, request.EventId)
                );
            }

            capabilities = propertyAccess.EffectiveCapabilities;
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
        var unchanged = await readAccess.EnsureUnchangedAsync(
            reader.ReaderId,
            reader.Version,
            cancellationToken
        );
        if (unchanged.IsFailure)
        {
            return Result<AuditDetailDto>.Failure(unchanged.Error);
        }

        return Result<AuditDetailDto>.Success(
            detail.Value with
            {
                Event = enriched[0],
                References = currentReferences,
            }
        );
    }
}
