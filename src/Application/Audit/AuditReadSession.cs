using BHMS_Backend.Application.Common.Exceptions;
using ValidationException = BHMS_Backend.Application.Common.Exceptions.ValidationException;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using FluentValidation.Results;

namespace BHMS_Backend.Application.Audit;

public sealed class AuditReadSession(
    IAccessService access,
    IUser user,
    TimeProvider timeProvider,
    IAuditCursorCodec codec)
{
    public async Task<(Guid ReaderId, Guid Version, PropertyScope Scope)> AuthorizeAsync(
        Guid? propertyId, CancellationToken cancellationToken)
    {
        var readerId = user.Id ?? throw new UnauthorizedAccessException();
        var version = await access.GetAccessVersionAsync(readerId, cancellationToken);
        var scope = await access.GetPropertyScopeAsync(readerId, Capabilities.AuditRead, cancellationToken);

        if (!scope.HasGlobalAccess && scope.PropertyIds.Count == 0)
        {
            throw new ForbiddenAccessException();
        }

        if (propertyId.HasValue && !scope.HasGlobalAccess && !scope.PropertyIds.Contains(propertyId.Value))
        {
            throw new NotFoundException("Property", propertyId.Value.ToString("D"));
        }

        // Global readers must also resolve an explicitly requested Property authoritatively.
        if (propertyId.HasValue && scope.HasGlobalAccess)
        {
            await access.GetPropertyAccessAsync(readerId, propertyId.Value, cancellationToken);
        }

        return (readerId, version, scope);
    }

    public async Task EnsureUnchangedAsync(
        Guid readerId,
        Guid version,
        CancellationToken cancellationToken)
    {
        if (await access.GetAccessVersionAsync(readerId, cancellationToken) != version)
        {
            throw new ForbiddenAccessException();
        }
    }

    public (AuditFilters Filters, AuditCursor? Cursor) Normalize(
        AuditFilters input,
        string? token,
        string purpose,
        Guid readerId,
        Guid version)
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
            var cursor = codec.Unprotect(token);

            if (cursor.Version != 1
                || cursor.Purpose != purpose
                || cursor.ReaderId != readerId
                || cursor.AccessVersion != version
                || cursor.Filters.ToUtc is null
                || cursor.Filters.Limit is null or < 1
                || cursor.Filters.Limit > (purpose == "events" ? 100 : 50)
                || cursor.LastId == Guid.Empty
                || purpose == "events" && cursor.LastOccurredAtUtc is null
                || purpose == "actors" && cursor.LastDisplayName is null)
            {
                throw InvalidCursor();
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
                normalized.Search ?? cursor.Filters.Search);

            if (merged != cursor.Filters)
            {
                throw InvalidCursor();
            }

            return (cursor.Filters, cursor);
        }

        var now = timeProvider.GetUtcNow();
        var fullHistory = purpose == "events" && (normalized.ResourceId.HasValue || normalized.WorkflowReference is not null);

        return (normalized with
        {
            FromUtc = normalized.FromUtc ?? (fullHistory ? null : now.AddDays(-7)),
            ToUtc = normalized.ToUtc ?? now,
            Limit = normalized.Limit ?? (purpose == "events" ? 50 : 20),
        }, null);
    }

    public string NextCursor(
        string purpose,
        Guid readerId,
        Guid version,
        AuditFilters filters,
        Guid lastId,
        DateTimeOffset? occurredAt = null,
        string? displayName = null) =>
        codec.Protect(new AuditCursor(
            1,
            purpose,
            readerId,
            version,
            filters,
            lastId,
            occurredAt,
            displayName));

    public static ValidationException InvalidCursor() =>
        new(
            [new ValidationFailure("cursor", "The continuation is invalid or access changed. Restart the search.")]);

    private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
