namespace BHMS_Backend.Application.Properties.Hierarchy;

public sealed record HierarchyPage<T>(IReadOnlyList<T> Items, int TotalCount, int Page, int PageSize);
