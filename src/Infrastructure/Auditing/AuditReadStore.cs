using System.Linq.Expressions;
using System.Text.Json;
using BHMS_Backend.Application.Audit;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace BHMS_Backend.Infrastructure.Auditing;

public sealed class AuditReadStore(ApplicationDbContext context) : IAuditReadStore
{
    private static readonly JsonSerializerOptions s_jsonOptions = new(JsonSerializerDefaults.Web);

    private static readonly Expression<Func<AuditEvent, AuditSummary>> s_summaryProjection = value => new(
        value.Id,
        value.OccurredAtUtc,
        value.ActorKind,
        value.ActorId,
        value.Action,
        value.ResourceType,
        value.ResourceId,
        value.PropertyId,
        value.ResourceReference,
        value.Outcome,
        value.ReasonCode,
        value.WorkflowReference);

    private static readonly Func<AuditEvent, AuditSummary> s_detailSummary = s_summaryProjection.Compile();

    private IQueryable<AuditEvent> ScopedEvents(PropertyScope scope)
    {
        var query = context.AuditEvents.AsNoTracking();

        if (!scope.HasGlobalAccess)
        {
            var propertyIds = scope.PropertyIds.ToArray();
            query = query.Where(value => value.PropertyId.HasValue && propertyIds.Contains(value.PropertyId.Value));
        }

        return query;
    }

    private IQueryable<AuditEvent> Filter(PropertyScope scope, AuditFilters filters)
    {
        var query = ScopedEvents(scope);

        if (filters.PropertyId.HasValue)
        {
            query = query.Where(x => x.PropertyId == filters.PropertyId);
        }

        if (filters.ActorId.HasValue)
        {
            query = query.Where(x => x.ActorId == filters.ActorId);
        }

        if (filters.ActorKind is not null)
        {
            query = query.Where(x => x.ActorKind == filters.ActorKind);
        }

        if (filters.Action is not null)
        {
            query = query.Where(x => x.Action == filters.Action);
        }

        if (filters.ResourceType is not null)
        {
            query = query.Where(x => x.ResourceType == filters.ResourceType);
        }

        if (filters.ResourceId.HasValue)
        {
            query = query.Where(x => x.ResourceId == filters.ResourceId);
        }

        if (filters.Outcome is not null)
        {
            query = query.Where(x => x.Outcome == filters.Outcome);
        }

        if (filters.ReasonCode is not null)
        {
            query = query.Where(x => x.ReasonCode == filters.ReasonCode);
        }

        if (filters.WorkflowReference is not null)
        {
            query = query.Where(x => x.WorkflowReference == filters.WorkflowReference);
        }

        if (filters.FromUtc.HasValue)
        {
            query = query.Where(x => x.OccurredAtUtc >= filters.FromUtc);
        }

        if (filters.ToUtc.HasValue)
        {
            query = query.Where(x => x.OccurredAtUtc < filters.ToUtc);
        }

        return query;
    }

    public async Task<IReadOnlyList<AuditSummary>> ReadEventsAsync(
        PropertyScope scope,
        AuditFilters filters,
        AuditCursor? cursor,
        CancellationToken cancellationToken)
    {
        var query = Filter(scope, filters);

        if (cursor is not null)
        {
            var time = cursor.LastOccurredAtUtc!.Value;
            var id = cursor.LastId;
            query = query.Where(x => EF.Functions.LessThan(ValueTuple.Create(x.OccurredAtUtc, x.Id), ValueTuple.Create(time, id)));
        }

        return await query
            .OrderByDescending(x => x.OccurredAtUtc)
            .ThenByDescending(x => x.Id)
            .Take(filters.Limit!.Value + 1)
            .Select(s_summaryProjection)
            .ToListAsync(cancellationToken);
    }

    public async Task<AuditStoredDetail?> ReadDetailAsync(
        PropertyScope scope,
        Guid eventId,
        CancellationToken cancellationToken)
    {
        var value = await ScopedEvents(scope).SingleOrDefaultAsync(x => x.Id == eventId, cancellationToken);

        if (value is null)
        {
            return null;
        }

        return new(
            s_detailSummary(value),
            value.RequiredCapability,
            new(
                value.ActorKind,
                value.ActorId,
                JsonSerializer.Deserialize<AuditActorRole[]>(value.ActorRolesJson, s_jsonOptions) ?? [],
                JsonSerializer.Deserialize<string[]>(value.ActorCapabilitiesJson, s_jsonOptions) ?? []),
            JsonSerializer.Deserialize<AuditFieldChange[]>(value.ChangesJson, s_jsonOptions) ?? [],
            value.BusinessReason,
            value.TraceId);
    }

    public async Task<IReadOnlyList<AuditActorItem>> ReadActorsAsync(
        PropertyScope scope,
        AuditFilters filters,
        AuditCursor? cursor,
        CancellationToken cancellationToken)
    {
        var events = Filter(scope, filters);
        var users = context.Users.AsNoTracking().Where(user => events.Any(value => value.ActorId == user.Id));

        if (filters.Search is not null)
        {
            var search = filters.Search.ToUpperInvariant();
            users = users.Where(user => user.DisplayName != null && user.DisplayName.ToUpper().Contains(search));
        }

        if (cursor is not null)
        {
            var name = cursor.LastDisplayName!;
            var id = cursor.LastId;

            users = users.Where(user =>
                EF.Functions.GreaterThan(
                    ValueTuple.Create(user.DisplayName ?? "", user.Id),
                    ValueTuple.Create(name, id)));
        }

        return await users
            .OrderBy(user => user.DisplayName ?? "")
            .ThenBy(user => user.Id)
            .Take(filters.Limit!.Value + 1)
            .Select(user => new AuditActorItem(user.Id, user.DisplayName ?? "", user.IsActive))
            .ToListAsync(cancellationToken);
    }
}
