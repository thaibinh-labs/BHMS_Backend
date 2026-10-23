using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Audit;

public sealed class AuditReadSession(
    IAccessService access,
    IUser user,
    TimeProvider timeProvider,
    IAuditCursorCodec codec
)
{
    public async Task<Result<AuditReaderSession>> AuthorizeAsync(
        Guid? propertyId,
        CancellationToken cancellationToken
    )
    {
        if (user.Id is not { } readerId)
        {
            return Result<AuditReaderSession>.Failure(ApplicationErrors.Unauthenticated());
        }

        var version = await access.GetAccessVersionAsync(readerId, cancellationToken);
        var scope = await access.GetPropertyScopeAsync(
            readerId,
            Capabilities.AuditRead,
            cancellationToken
        );

        if (!scope.HasGlobalAccess && scope.PropertyIds.Count == 0)
        {
            return Result<AuditReaderSession>.Failure(ApplicationErrors.Forbidden());
        }

        if (
            propertyId.HasValue
            && !scope.HasGlobalAccess
            && !scope.PropertyIds.Contains(propertyId.Value)
        )
        {
            return Result<AuditReaderSession>.Failure(
                ApplicationErrors.NotFound(ResourceNames.Property, propertyId.Value)
            );
        }

        // Global readers must also resolve an explicitly requested Property authoritatively.
        if (propertyId.HasValue && scope.HasGlobalAccess)
        {
            var accessOutcome = await access.GetPropertyAccessAsync(
                readerId,
                propertyId.Value,
                cancellationToken
            );
            if (accessOutcome.IsFailure)
            {
                return Result<AuditReaderSession>.Failure(accessOutcome.Error);
            }
        }

        return Result<AuditReaderSession>.Success(new(readerId, version, scope));
    }

    public async Task<Result> EnsureUnchangedAsync(
        Guid readerId,
        Guid version,
        CancellationToken cancellationToken
    )
    {
        if (await access.GetAccessVersionAsync(readerId, cancellationToken) != version)
        {
            return Result.Failure(ApplicationErrors.Forbidden());
        }
        return Result.Success();
    }

    public Result<AuditSearch> Normalize(
        AuditFilters input,
        string? token,
        string purpose,
        Guid readerId,
        Guid version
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

            if (
                cursor.Version != 1
                || cursor.Purpose != purpose
                || cursor.ReaderId != readerId
                || cursor.AccessVersion != version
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
        Guid version,
        AuditFilters filters,
        Guid lastId,
        DateTimeOffset? occurredAt = null,
        string? displayName = null
    ) =>
        codec.Protect(
            new AuditCursor(1, purpose, readerId, version, filters, lastId, occurredAt, displayName)
        );

    private static string? Text(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed record AuditReaderSession(Guid ReaderId, Guid Version, PropertyScope Scope);

public sealed record AuditSearch(AuditFilters Filters, AuditCursor? Cursor);
