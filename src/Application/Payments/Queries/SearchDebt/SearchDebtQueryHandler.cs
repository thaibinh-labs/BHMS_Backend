using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Invoices;

namespace BHMS_Backend.Application.Payments.Queries.SearchDebt;

public sealed class SearchDebtQueryHandler(IApplicationDbContext context, TimeProvider timeProvider)
    : IRequestHandler<SearchDebtQuery, Result<PagedResult<DebtRowDto>>>
{
    public async Task<Result<PagedResult<DebtRowDto>>> Handle(
        SearchDebtQuery request,
        CancellationToken cancellationToken
    )
    {
        var today = BusinessCalendar.Today(timeProvider.GetUtcNow());
        var page = await DebtFilter
            .Open(context, request, today)
            .OrderBy(item => item.DueDate)
            .ThenBy(item => item.Code)
            .ToPagedResultAsync(request, item => item, cancellationToken);
        if (page.IsFailure)
        {
            return Result<PagedResult<DebtRowDto>>.Failure(page.Error);
        }
        var value = page.Value;
        return Result<PagedResult<DebtRowDto>>.Success(
            new(
                [
                    .. value.Items.Select(item =>
                    {
                        var outstanding = InvoiceSettlement.Outstanding(item.Total, item.Paid);
                        return new DebtRowDto(
                            item.InvoiceId,
                            item.Code,
                            item.ContractId,
                            item.ContractCode,
                            item.RoomCode,
                            item.RecipientName,
                            InvoiceValues.MonthCode(item.Month),
                            item.DueDate,
                            item.Total,
                            item.Paid,
                            outstanding,
                            InvoiceSettlement.StatusOf(item.Total, item.Paid).ToCanonicalValue(),
                            InvoiceSettlement.IsOverdue(outstanding, item.DueDate, today)
                        );
                    }),
                ],
                value.TotalCount,
                value.Page,
                value.PageSize
            )
        );
    }
}
