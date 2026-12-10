namespace BHMS_Backend.Application.Payments.Queries;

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
}
