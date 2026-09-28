using BHMS_Backend.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace BHMS_Backend.Infrastructure.Auditing;

public sealed class AuditReadStore(IDbContextFactory<AuditDbContext> contextFactory) : IAuditReadStore
{
    public async Task<AuditReadPage> SearchAsync(AuditReadFilter filter, bool hasGlobalScope,
        IReadOnlyCollection<Guid> propertyIds, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var query = context.AuditEvents.AsNoTracking().AsQueryable();

        // Scope is the mandatory base relation; filters and total count are applied after it.
        if (!hasGlobalScope)
        {
            var scopedIds = propertyIds.ToArray();
            query = query.Where(item => item.PropertyId.HasValue && scopedIds.Contains(item.PropertyId.Value));
        }
        if (filter.PropertyId is Guid propertyId)
        {
            query = query.Where(item => item.PropertyId == propertyId);
        }

        if (filter.ResourceType is not null)
        {
            query = query.Where(item => item.ResourceType == filter.ResourceType);
        }

        if (filter.ResourceId is Guid resourceId)
        {
            query = query.Where(item => item.ResourceId == resourceId);
        }

        if (filter.Action is not null)
        {
            query = query.Where(item => item.Action == filter.Action);
        }

        if (filter.Outcome is not null)
        {
            query = query.Where(item => item.Outcome == filter.Outcome);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(item => item.OccurredAtUtc)
            .ThenByDescending(item => item.Id)
            .Skip((filter.Page - 1) * filter.PageSize)
            .Take(filter.PageSize)
            .Select(item => new AuditReadItem(
                item.Id,
                item.OccurredAtUtc,
                item.Action,
                item.ResourceType,
                item.ResourceId,
                item.PropertyId,
                item.Outcome,
                item.ReasonCode,
                item.ChangesJson))
            .ToListAsync(cancellationToken);
        return new AuditReadPage(items, totalCount, filter.Page, filter.PageSize);
    }
}
