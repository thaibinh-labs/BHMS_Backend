using BHMS_Backend.Application.Audit.Visibility;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Audit;

public sealed class GetAuditEventsQueryHandler(
    IAuditReadStore store,
    AuditReadSession session,
    AuditReadProjector projector)
    : IRequestHandler<GetAuditEventsQuery, AuditPage<AuditSummary>>
{
    public async Task<AuditPage<AuditSummary>> Handle(GetAuditEventsQuery request, CancellationToken cancellationToken)
    {
        var reader = await session.AuthorizeAsync(request.PropertyId, cancellationToken);
        var (filters, cursor) = session.Normalize(
            request.ToFilters(),
            request.Cursor,
            "events",
            reader.ReaderId,
            reader.Version);

        // Cursor-only continuation must authorize its protected Property too.
        if (filters.PropertyId != request.PropertyId)
        {
            await session.AuthorizeAsync(filters.PropertyId, cancellationToken);
        }

        var rows = await store.ReadEventsAsync(
            reader.Scope,
            filters,
            cursor,
            cancellationToken);
        var items = rows.Take(filters.Limit!.Value).Select(projector.Summary).ToArray();
        var hasMore = rows.Count > items.Length;

        await session.EnsureUnchangedAsync(reader.ReaderId, reader.Version, cancellationToken);

        return new(
            items,
            hasMore,
            hasMore
                ? session.NextCursor(
                    "events",
                    reader.ReaderId,
                    reader.Version,
                    filters,
                    items[^1].Id,
                    items[^1].OccurredAtUtc)
                : null,
            filters.FromUtc,
            filters.ToUtc!.Value);
    }
}

public sealed class GetAuditActorsQueryHandler(IAuditReadStore store, AuditReadSession session)
    : IRequestHandler<GetAuditActorsQuery, AuditPage<AuditActorItem>>
{
    public async Task<AuditPage<AuditActorItem>> Handle(GetAuditActorsQuery request, CancellationToken cancellationToken)
    {
        var reader = await session.AuthorizeAsync(request.PropertyId, cancellationToken);
        var (filters, cursor) = session.Normalize(
            request.ToFilters(),
            request.Cursor,
            "actors",
            reader.ReaderId,
            reader.Version);

        if (filters.PropertyId != request.PropertyId)
        {
            await session.AuthorizeAsync(filters.PropertyId, cancellationToken);
        }

        var rows = await store.ReadActorsAsync(
            reader.Scope,
            filters,
            cursor,
            cancellationToken);
        var items = rows.Take(filters.Limit!.Value).ToArray();
        var hasMore = rows.Count > items.Length;

        await session.EnsureUnchangedAsync(reader.ReaderId, reader.Version, cancellationToken);

        return new(
            items,
            hasMore,
            hasMore
                ? session.NextCursor(
                    "actors",
                    reader.ReaderId,
                    reader.Version,
                    filters,
                    items[^1].Id,
                    displayName: items[^1].DisplayName)
                : null,
            filters.FromUtc,
            filters.ToUtc!.Value);
    }
}

public sealed class GetAuditDetailQueryHandler(
    IAuditReadStore store,
    AuditReadSession session,
    IAccessService access,
    AuditReadProjector projector)
    : IRequestHandler<GetAuditDetailQuery, AuditDetail>
{
    public async Task<AuditDetail> Handle(GetAuditDetailQuery request, CancellationToken cancellationToken)
    {
        var reader = await session.AuthorizeAsync(null, cancellationToken);
        var stored = await store.ReadDetailAsync(reader.Scope, request.EventId, cancellationToken)
            ?? throw new NotFoundException("AuditEvent", request.EventId.ToString("D"));

        IReadOnlyCollection<string> capabilities = [];

        if (!reader.Scope.HasGlobalAccess && stored.Event.PropertyId is { } propertyId)
        {
            var propertyAccess = await access.GetPropertyAccessAsync(reader.ReaderId, propertyId, cancellationToken);

            if (!propertyAccess.EffectiveCapabilities.Contains(Capabilities.AuditRead))
            {
                throw new NotFoundException("AuditEvent", request.EventId.ToString("D"));
            }

            capabilities = propertyAccess.EffectiveCapabilities;
        }

        var detail = projector.Detail(
            stored,
            new AuditReaderContext(reader.Scope.HasGlobalAccess, stored.Event.PropertyId, capabilities));

        await session.EnsureUnchangedAsync(reader.ReaderId, reader.Version, cancellationToken);

        return detail;
    }
}

public sealed class GetAuditFilterOptionsQueryHandler(AuditReadSession session, AuditContractCatalog catalog)
    : IRequestHandler<GetAuditFilterOptionsQuery, AuditFilterOptions>
{
    public async Task<AuditFilterOptions> Handle(GetAuditFilterOptionsQuery request, CancellationToken cancellationToken)
    {
        var reader = await session.AuthorizeAsync(null, cancellationToken);

        await session.EnsureUnchangedAsync(reader.ReaderId, reader.Version, cancellationToken);

        return catalog.Options;
    }
}
