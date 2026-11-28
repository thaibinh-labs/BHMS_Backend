using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Audit;

public sealed class AuditSearchNormalizer(TimeProvider timeProvider, IAuditCursorCodec codec)
{
    // Version 1 cursors also carried the reader's access version.
    private const int CursorVersion = 2;

    public Result<AuditSearch> Normalize(
        AuditFilters input,
        string? token,
        string purpose,
        Guid readerId
    )
    {
        var normalized = input with
        {
            Action = Text(input.Action),
            ResourceType = Text(input.ResourceType),
            ReasonCode = Text(input.ReasonCode),
            WorkflowReference = Text(input.WorkflowReference),
            Search = Text(input.Search),
            FromUtc = input.FromUtc?.ToUniversalTime(),
            ToUtc = input.ToUtc?.ToUniversalTime(),
        };

        if (token is not null)
        {
            var decoded = codec.Unprotect(token);
            if (decoded.IsFailure)
            {
                return Result<AuditSearch>.Failure(decoded.Error);
            }

            var cursor = decoded.Value;

            // A cursor is bound to its reader, purpose and filters; access is checked on every page.
            if (
                cursor.Version != CursorVersion
                || cursor.Purpose != purpose
                || cursor.ReaderId != readerId
                || cursor.Filters is null
                || cursor.Filters.ToUtc is null
                || cursor.Filters.Limit is null or < 1
                || cursor.Filters.Limit
                    > (
                        purpose == AuditCursorPurposes.Events
                            ? AuditReadLimits.EventsMaxLimit
                            : AuditReadLimits.ActorsMaxLimit
                    )
                || cursor.LastId == Guid.Empty
                || purpose == AuditCursorPurposes.Events && cursor.LastOccurredAtUtc is null
                || purpose == AuditCursorPurposes.Actors && cursor.LastDisplayName is null
            )
            {
                return Result<AuditSearch>.Failure(AuditErrors.InvalidCursor());
            }

            // Supplied continuation filters must match; omitted values reuse protected defaults.
            var merged = new AuditFilters(
                normalized.PropertyId ?? cursor.Filters.PropertyId,
                normalized.ActorId ?? cursor.Filters.ActorId,
                normalized.ActorKind ?? cursor.Filters.ActorKind,
                normalized.Action ?? cursor.Filters.Action,
                normalized.ResourceType ?? cursor.Filters.ResourceType,
                normalized.ResourceId ?? cursor.Filters.ResourceId,
                normalized.Outcome ?? cursor.Filters.Outcome,
                normalized.ReasonCode ?? cursor.Filters.ReasonCode,
                normalized.WorkflowReference ?? cursor.Filters.WorkflowReference,
                normalized.FromUtc ?? cursor.Filters.FromUtc,
                normalized.ToUtc ?? cursor.Filters.ToUtc,
                normalized.Limit ?? cursor.Filters.Limit,
                normalized.Search ?? cursor.Filters.Search
            );

            if (merged != cursor.Filters)
            {
                return Result<AuditSearch>.Failure(AuditErrors.InvalidCursor());
            }

            return Result<AuditSearch>.Success(new(cursor.Filters, cursor));
        }

        var now = timeProvider.GetUtcNow();
        var fullHistory =
            purpose == AuditCursorPurposes.Events
            && (normalized.ResourceId.HasValue || normalized.WorkflowReference is not null);

        return Result<AuditSearch>.Success(
            new(
                normalized with
                {
                    FromUtc = normalized.FromUtc ?? (fullHistory ? null : now.AddDays(-7)),
                    ToUtc = normalized.ToUtc ?? now,
                    Limit =
                        normalized.Limit
                        ?? (
                            purpose == AuditCursorPurposes.Events
                                ? AuditReadLimits.EventsDefaultLimit
                                : AuditReadLimits.ActorsDefaultLimit
                        ),
                },
                null
            )
        );
    }

    public string NextCursor(
        string purpose,
        Guid readerId,
        AuditFilters filters,
        Guid lastId,
        DateTimeOffset? occurredAt = null,
        string? displayName = null
    ) =>
        codec.Protect(
            new AuditCursor(
                CursorVersion,
                purpose,
                readerId,
                filters,
                lastId,
                occurredAt,
                displayName
            )
        );

    private static string? Text(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed record AuditSearch(AuditFilters Filters, AuditCursor? Cursor);
