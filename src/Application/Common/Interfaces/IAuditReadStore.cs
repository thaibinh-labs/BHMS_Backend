namespace BHMS_Backend.Application.Common.Interfaces;

public sealed record AuditReadFilter(Guid? PropertyId, string? ResourceType, Guid? ResourceId,
    string? Action, string? Outcome, int Page, int PageSize);

public sealed record AuditReadItem(Guid Id, DateTimeOffset OccurredAtUtc, string Action,
    string ResourceType, Guid? ResourceId, Guid? PropertyId, string Outcome, string? ReasonCode,
    string ChangesJson);

public sealed record AuditReadPage(IReadOnlyList<AuditReadItem> Items, int TotalCount, int Page, int PageSize);

public interface IAuditReadStore
{
    Task<AuditReadPage> SearchAsync(AuditReadFilter filter, bool hasGlobalScope,
        IReadOnlyCollection<Guid> propertyIds, CancellationToken cancellationToken = default);
}
