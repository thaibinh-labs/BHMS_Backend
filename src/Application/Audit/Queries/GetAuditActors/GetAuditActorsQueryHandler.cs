using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Audit;

public sealed class GetAuditActorsQueryHandler(
    IAuditReadStore store,
    AuditReadAccess readAccess,
    AuditSearchNormalizer search
) : IRequestHandler<GetAuditActorsQuery, Result<AuditPage<AuditActorDto>>>
{
    public async Task<Result<AuditPage<AuditActorDto>>> Handle(
        GetAuditActorsQuery request,
        CancellationToken cancellationToken
    )
    {
        var authorization = await readAccess.AuthorizeAsync(request.PropertyId, cancellationToken);
        if (authorization.IsFailure)
        {
            return Result<AuditPage<AuditActorDto>>.Failure(authorization.Error);
        }

        var reader = authorization.Value;
        var normalization = search.Normalize(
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
            var continuation = await readAccess.AuthorizeAsync(
                filters.PropertyId,
                cancellationToken
            );
            if (continuation.IsFailure)
            {
                return Result<AuditPage<AuditActorDto>>.Failure(continuation.Error);
            }
        }

        var rows = await store.ReadActorsAsync(reader.Scope, filters, cursor, cancellationToken);
        var items = rows.Take(filters.Limit!.Value).ToArray();
        var hasMore = rows.Count > items.Length;

        var unchanged = await readAccess.EnsureUnchangedAsync(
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
                    ? search.NextCursor(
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
