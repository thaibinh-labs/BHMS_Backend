using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Payments.Queries;
using BHMS_Backend.Application.Reports.Common;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Invoices;

namespace BHMS_Backend.Application.Reports.Financial.Queries.SearchFinancialDebt;

public sealed class SearchFinancialDebtQueryHandler(
    IApplicationDbContext context,
    ICurrentAccess access,
    TimeProvider timeProvider
) : IRequestHandler<SearchFinancialDebtQuery, Result<ReportPage<FinancialDebtRowDto>>>
{
    private sealed class Source
    {
        public required Guid InvoiceId { get; init; }
        public required string Code { get; init; }
        public required Guid PropertyId { get; init; }
        public required string PropertyCode { get; init; }
        public required string PropertyOrder { get; init; }
        public required Guid ContractId { get; init; }
        public required string ContractCode { get; init; }
        public required Guid RoomId { get; init; }
        public required string RoomCode { get; init; }
        public required string RecipientName { get; init; }
        public required DateOnly Month { get; init; }
        public required DateOnly DueDate { get; init; }
        public required long Total { get; init; }
        public required long Paid { get; init; }
    }

    /// <summary>The request's filters with the overdue bucket turned into a due-date window.</summary>
    private sealed class Criteria(SearchFinancialDebtQuery query, DateOnly today) : IDebtCriteria
    {
        public Guid? ContractId => query.ContractId;
        public Guid? RoomId => query.RoomId;
        public string? RoomCode => query.RoomCode;
        public bool? OverdueOnly => query.OverdueOnly;
        public string? Recipient => query.Recipient;
        public long? MinOutstanding => query.MinOutstanding;
        public long? MaxOutstanding => query.MaxOutstanding;

        public DateOnly? DueFrom =>
            Latest(
                query.DueFrom,
                query.Bucket switch
                {
                    DebtBucketNames.Days1To7 => FinancialRules.OldestDueDateOfFirstBucket(today),
                    DebtBucketNames.Days8To30 => FinancialRules.OldestDueDateOfSecondBucket(today),
                    _ => null,
                }
            );

        public DateOnly? DueTo =>
            Earliest(
                query.DueTo,
                query.Bucket switch
                {
                    DebtBucketNames.Days1To7 => today.AddDays(-1),
                    DebtBucketNames.Days8To30 => FinancialRules
                        .OldestDueDateOfFirstBucket(today)
                        .AddDays(-1),
                    DebtBucketNames.Over30Days => FinancialRules
                        .OldestDueDateOfSecondBucket(today)
                        .AddDays(-1),
                    _ => null,
                }
            );

        private static DateOnly? Latest(DateOnly? first, DateOnly? second) =>
            first is null ? second
            : second is null ? first
            : first > second ? first
            : second;

        private static DateOnly? Earliest(DateOnly? first, DateOnly? second) =>
            first is null ? second
            : second is null ? first
            : first < second ? first
            : second;
    }

    public async Task<Result<ReportPage<FinancialDebtRowDto>>> Handle(
        SearchFinancialDebtQuery request,
        CancellationToken cancellationToken
    )
    {
        var today = BusinessCalendar.Today(timeProvider.GetUtcNow());
        var criteria = new Criteria(request, today);
        var canSeeRecipient = ReportVisibility.Holds(access.Scope, Capabilities.InvoiceRead);
        var page = await ReportPaging.ReadAsync(
            context,
            timeProvider,
            access,
            request,
            scope =>
                (
                    from item in DebtFilter.Open(context, scope, criteria, today)
                    join property in context.Properties.AsNoTracking()
                        on item.PropertyId equals property.Id
                    select new Source
                    {
                        InvoiceId = item.InvoiceId,
                        Code = item.Code,
                        PropertyId = item.PropertyId,
                        PropertyCode = property.Code.Value,
                        PropertyOrder = property.Code.NormalizedValue,
                        ContractId = item.ContractId,
                        ContractCode = item.ContractCode,
                        RoomId = item.RoomId,
                        RoomCode = item.RoomCode,
                        RecipientName = item.RecipientName,
                        Month = item.Month,
                        DueDate = item.DueDate,
                        Total = item.Total,
                        Paid = item.Paid,
                    }
                )
                    .OrderBy(row => row.PropertyOrder)
                    .ThenBy(row => row.PropertyId)
                    .ThenBy(row => row.DueDate)
                    .ThenBy(row => row.Code)
                    .ThenBy(row => row.InvoiceId),
            row => row,
            row =>
            {
                var outstanding = InvoiceSettlement.Outstanding(row.Total, row.Paid);
                var overdue = InvoiceSettlement.IsOverdue(outstanding, row.DueDate, today);
                return new FinancialDebtRowDto(
                    row.InvoiceId,
                    row.Code,
                    row.PropertyId,
                    row.PropertyCode,
                    row.ContractId,
                    row.ContractCode,
                    row.RoomId,
                    row.RoomCode,
                    canSeeRecipient(row.PropertyId) ? row.RecipientName : null,
                    InvoiceValues.MonthCode(row.Month),
                    row.DueDate,
                    row.Total,
                    row.Paid,
                    outstanding,
                    InvoiceSettlement.StatusOf(row.Total, row.Paid).ToCanonicalValue(),
                    overdue,
                    overdue ? today.DayNumber - row.DueDate.DayNumber : 0
                );
            },
            cancellationToken
        );
        if (page.IsFailure || request.GeneratedAt is not { } since)
        {
            return page;
        }
        var scopeNow = ReportScope.Resolve(request.PropertyIds, access.Scope);
        var changed = await SourceChanges.InvoicesAsync(
            context,
            scopeNow,
            since,
            includeAllocations: true,
            cancellationToken
        );
        return Result<ReportPage<FinancialDebtRowDto>>.Success(
            page.Value with
            {
                OutOfDate = changed,
            }
        );
    }
}
