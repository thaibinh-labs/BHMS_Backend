using BHMS_Backend.Application.Reports.Financial;

namespace BHMS_Backend.Application.Payments.Queries;

internal sealed record DebtPropertyTotals(
    Guid PropertyId,
    int Count,
    long Outstanding,
    long Overdue
);

internal sealed record DebtOverview(
    int Count,
    long Outstanding,
    long Overdue,
    long Days1To7,
    long Days8To30,
    long Over30Days
);

internal static class DebtTotals
{
    /// <summary>
    /// Count, outstanding and overdue of the open debt in one query. Overdue is strictly after the
    /// due date.
    /// </summary>
    internal static async Task<DebtTotalsDto> OfAsync(
        IQueryable<DebtItem> open,
        DateOnly today,
        CancellationToken cancellationToken
    )
    {
        var row = await open.GroupBy(_ => 1)
            .Select(group => new
            {
                Count = group.Count(),
                Outstanding = group.Sum(item => item.Total - item.Paid),
                Overdue = group.Sum(item => item.DueDate < today ? item.Total - item.Paid : 0L),
            })
            .SingleOrDefaultAsync(cancellationToken);
        return row is null ? new(0, 0, 0) : new(row.Count, row.Outstanding, row.Overdue);
    }

    /// <summary>The same figures per Property in one query, so a total is the sum of its parts.</summary>
    internal static async Task<List<DebtPropertyTotals>> ByPropertyAsync(
        IQueryable<DebtItem> open,
        DateOnly today,
        CancellationToken cancellationToken
    ) =>
        await open.GroupBy(item => item.PropertyId)
            .Select(group => new DebtPropertyTotals(
                group.Key,
                group.Count(),
                group.Sum(item => item.Total - item.Paid),
                group.Sum(item => item.DueDate < today ? item.Total - item.Paid : 0L)
            ))
            .ToListAsync(cancellationToken);

    /// <summary>
    /// The totals and the overdue buckets in one pass; each overdue Invoice is in exactly one
    /// bucket, so the buckets add up to the overdue total.
    /// </summary>
    internal static async Task<DebtOverview> OverviewAsync(
        IQueryable<DebtItem> open,
        DateOnly today,
        CancellationToken cancellationToken
    )
    {
        var oldestOfFirst = FinancialRules.OldestDueDateOfFirstBucket(today);
        var oldestOfSecond = FinancialRules.OldestDueDateOfSecondBucket(today);
        var row = await open.GroupBy(_ => 1)
            .Select(group => new DebtOverview(
                group.Count(),
                group.Sum(item => item.Total - item.Paid),
                group.Sum(item => item.DueDate < today ? item.Total - item.Paid : 0L),
                group.Sum(item =>
                    item.DueDate < today && item.DueDate >= oldestOfFirst
                        ? item.Total - item.Paid
                        : 0L
                ),
                group.Sum(item =>
                    item.DueDate < oldestOfFirst && item.DueDate >= oldestOfSecond
                        ? item.Total - item.Paid
                        : 0L
                ),
                group.Sum(item => item.DueDate < oldestOfSecond ? item.Total - item.Paid : 0L)
            ))
            .SingleOrDefaultAsync(cancellationToken);
        return row ?? new(0, 0, 0, 0, 0, 0);
    }
}
