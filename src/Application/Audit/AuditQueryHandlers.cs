using AutoMapper;
using BHMS_Backend.Application.Audit.Visibility;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Audit;

public sealed class GetAuditEventsQueryHandler(
    IAuditReadStore store,
    AuditReadSession session,
    AuditReadProjector projector,
    AuditIdentityEnricher identities
) : IRequestHandler<GetAuditEventsQuery, Result<AuditPage<AuditSummaryDto>>>
{
    public async Task<Result<AuditPage<AuditSummaryDto>>> Handle(
        GetAuditEventsQuery request,
        CancellationToken cancellationToken
    )
    {
        var authorization = await session.AuthorizeAsync(request.PropertyId, cancellationToken);
        if (authorization.IsFailure)
        {
            return Result<AuditPage<AuditSummaryDto>>.Failure(authorization.Error);
        }

        var reader = authorization.Value;
        var normalization = session.Normalize(
            request.ToFilters(),
            request.Cursor,
            AuditCursorPurposes.Events,
            reader.ReaderId,
            reader.Version
        );
        if (normalization.IsFailure)
        {
            return Result<AuditPage<AuditSummaryDto>>.Failure(normalization.Error);
        }

        var (filters, cursor) = normalization.Value;

        // Cursor-only continuation must authorize its protected Property too.
        if (filters.PropertyId != request.PropertyId)
        {
            var continuation = await session.AuthorizeAsync(filters.PropertyId, cancellationToken);
            if (continuation.IsFailure)
            {
                return Result<AuditPage<AuditSummaryDto>>.Failure(continuation.Error);
            }
        }

        var rows = await store.ReadEventsAsync(reader.Scope, filters, cursor, cancellationToken);
        var items = rows.Take(filters.Limit!.Value).Select(projector.Summary).ToArray();
        var hasMore = rows.Count > items.Length;
        items = await identities.EnrichAsync(items, reader, cancellationToken);

        var unchanged = await session.EnsureUnchangedAsync(
            reader.ReaderId,
            reader.Version,
            cancellationToken
        );
        if (unchanged.IsFailure)
        {
            return Result<AuditPage<AuditSummaryDto>>.Failure(unchanged.Error);
        }

        return Result<AuditPage<AuditSummaryDto>>.Success(
            new(
                items,
                hasMore,
                hasMore
                    ? session.NextCursor(
                        AuditCursorPurposes.Events,
                        reader.ReaderId,
                        reader.Version,
                        filters,
                        items[^1].Id,
                        items[^1].OccurredAtUtc
                    )
                    : null,
                filters.FromUtc,
                filters.ToUtc!.Value
            )
        );
    }
}

public sealed class GetAuditActorsQueryHandler(IAuditReadStore store, AuditReadSession session)
    : IRequestHandler<GetAuditActorsQuery, Result<AuditPage<AuditActorDto>>>
{
    public async Task<Result<AuditPage<AuditActorDto>>> Handle(
        GetAuditActorsQuery request,
        CancellationToken cancellationToken
    )
    {
        var authorization = await session.AuthorizeAsync(request.PropertyId, cancellationToken);
        if (authorization.IsFailure)
        {
            return Result<AuditPage<AuditActorDto>>.Failure(authorization.Error);
        }

        var reader = authorization.Value;
        var normalization = session.Normalize(
            request.ToFilters(),
            request.Cursor,
            AuditCursorPurposes.Actors,
            reader.ReaderId,
            reader.Version
        );
        if (normalization.IsFailure)
        {
            return Result<AuditPage<AuditActorDto>>.Failure(normalization.Error);
        }

        var (filters, cursor) = normalization.Value;

        if (filters.PropertyId != request.PropertyId)
        {
            var continuation = await session.AuthorizeAsync(filters.PropertyId, cancellationToken);
            if (continuation.IsFailure)
            {
                return Result<AuditPage<AuditActorDto>>.Failure(continuation.Error);
            }
        }

        var rows = await store.ReadActorsAsync(reader.Scope, filters, cursor, cancellationToken);
        var items = rows.Take(filters.Limit!.Value).ToArray();
        var hasMore = rows.Count > items.Length;

        var unchanged = await session.EnsureUnchangedAsync(
            reader.ReaderId,
            reader.Version,
            cancellationToken
        );
        if (unchanged.IsFailure)
        {
            return Result<AuditPage<AuditActorDto>>.Failure(unchanged.Error);
        }

        return Result<AuditPage<AuditActorDto>>.Success(
            new(
                items,
                hasMore,
                hasMore
                    ? session.NextCursor(
                        AuditCursorPurposes.Actors,
                        reader.ReaderId,
                        reader.Version,
                        filters,
                        items[^1].Id,
                        displayName: items[^1].DisplayName
                    )
                    : null,
                filters.FromUtc,
                filters.ToUtc!.Value
            )
        );
    }
}

public sealed class GetAuditDetailQueryHandler(
    IAuditReadStore store,
    AuditReadSession session,
    IAccessService access,
    AuditReadProjector projector,
    AuditIdentityEnricher identities
) : IRequestHandler<GetAuditDetailQuery, Result<AuditDetailDto>>
{
    public async Task<Result<AuditDetailDto>> Handle(
        GetAuditDetailQuery request,
        CancellationToken cancellationToken
    )
    {
        var authorization = await session.AuthorizeAsync(null, cancellationToken);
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
        var unchanged = await session.EnsureUnchangedAsync(
            reader.ReaderId,
            reader.Version,
            cancellationToken
        );
        if (unchanged.IsFailure)
        {
            return Result<AuditDetailDto>.Failure(unchanged.Error);
        }

        return Result<AuditDetailDto>.Success(detail.Value with { Event = enriched[0] });
    }
}

public sealed class GetAuditFilterOptionsQueryHandler(
    AuditReadSession session,
    AuditContractCatalog catalog,
    IMapper mapper
) : IRequestHandler<GetAuditFilterOptionsQuery, Result<AuditFilterOptionsDto>>
{
    public async Task<Result<AuditFilterOptionsDto>> Handle(
        GetAuditFilterOptionsQuery request,
        CancellationToken cancellationToken
    )
    {
        var authorization = await session.AuthorizeAsync(null, cancellationToken);
        if (authorization.IsFailure)
        {
            return Result<AuditFilterOptionsDto>.Failure(authorization.Error);
        }

        var reader = authorization.Value;

        var unchanged = await session.EnsureUnchangedAsync(
            reader.ReaderId,
            reader.Version,
            cancellationToken
        );
        if (unchanged.IsFailure)
        {
            return Result<AuditFilterOptionsDto>.Failure(unchanged.Error);
        }

        return Result<AuditFilterOptionsDto>.Success(
            mapper.Map<AuditFilterOptionsDto>(catalog.Options)
        );
    }
}
