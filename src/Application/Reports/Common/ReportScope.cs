using System.Linq.Expressions;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Reports.Common;

/// <summary>
/// The Properties a report reads: what the caller selected, cut down to what the caller's access
/// reaches. Global access reads every Property without listing any.
/// </summary>
public sealed class ReportScope
{
    private ReportScope(bool isGlobal, Guid[] propertyIds)
    {
        IsGlobal = isGlobal;
        Ids = propertyIds;
    }

    public bool IsGlobal { get; }

    public IReadOnlyList<Guid> PropertyIds => Ids;

    /// <summary>Nothing is readable, so the report is empty without asking the database.</summary>
    public bool IsEmpty => !IsGlobal && Ids.Length == 0;

    // Read through a member of this instance so EF Core sends one array parameter.
    private Guid[] Ids { get; }

    /// <summary>An empty selection means the whole access; a selection never widens it.</summary>
    public static ReportScope Resolve(IEnumerable<Guid>? selected, PropertyScope access)
    {
        var chosen = selected?.Distinct().ToArray() ?? [];
        if (chosen.Length == 0)
        {
            return access.HasGlobalAccess ? new(true, []) : new(false, [.. access.PropertyIds]);
        }
        return access.HasGlobalAccess
            ? new(false, chosen)
            : new(false, [.. chosen.Where(access.PropertyIds.Contains)]);
    }

    /// <summary>
    /// False when the caller holds the report capability at no Property at all, which is a denial
    /// rather than an empty report.
    /// </summary>
    public static bool Reaches(PropertyScope access) =>
        access.HasGlobalAccess || access.PropertyIds.Count > 0;

    public static ReportScope Of(Guid propertyId) => new(false, [propertyId]);

    public IQueryable<T> Apply<T>(IQueryable<T> source, Expression<Func<T, Guid>> propertyId)
    {
        if (IsGlobal)
        {
            return source;
        }
        var contains = Expression.Call(
            typeof(Enumerable),
            nameof(Enumerable.Contains),
            [typeof(Guid)],
            Expression.Property(Expression.Constant(this), nameof(Ids)),
            propertyId.Body
        );
        return source.Where(Expression.Lambda<Func<T, bool>>(contains, propertyId.Parameters));
    }
}
