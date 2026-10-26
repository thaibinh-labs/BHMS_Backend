using BHMS_Backend.Application.Audit.Visibility;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Audit;

public sealed class GetAuditEventsQueryHandler(
    IAuditReadStore store,
    AuditReadAccess readAccess,
    AuditSearchNormalizer search,
    AuditReadProjector projector,
    AuditIdentityEnricher identities
) : IRequestHandler<GetAuditEventsQuery, Result<AuditPage<AuditSummaryDto>>>
{
    public async Task<Result<AuditPage<AuditSummaryDto>>> Handle(
        GetAuditEventsQuery request,
        CancellationToken cancellationToken
    )
    {
        var authorization = await readAccess.AuthorizeAsync(request.PropertyId, cancellationToken);
        if (authorization.IsFailure)
        {
            return Result<AuditPage<AuditSummaryDto>>.Failure(authorization.Error);
        }

        var reader = authorization.Value;
        var normalization = search.Normalize(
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
            var continuation = await readAccess.AuthorizeAsync(
                filters.PropertyId,
                cancellationToken
            );
            if (continuation.IsFailure)
            {
                return Result<AuditPage<AuditSummaryDto>>.Failure(continuation.Error);
            }
        }

        var rows = await store.ReadEventsAsync(reader.Scope, filters, cursor, cancellationToken);
        var items = rows.Take(filters.Limit!.Value).Select(projector.Summary).ToArray();
        var hasMore = rows.Count > items.Length;
        items = await identities.EnrichAsync(items, reader, cancellationToken);

        var unchanged = await readAccess.EnsureUnchangedAsync(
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
                    ? search.NextCursor(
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
