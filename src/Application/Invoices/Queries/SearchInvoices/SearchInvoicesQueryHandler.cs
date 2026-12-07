using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Invoices;

namespace BHMS_Backend.Application.Invoices.Queries.SearchInvoices;

public sealed class SearchInvoicesQueryHandler(
    IApplicationDbContext context,
    TimeProvider timeProvider
) : IRequestHandler<SearchInvoicesQuery, Result<PagedResult<InvoiceSummaryDto>>>
{
    public async Task<Result<PagedResult<InvoiceSummaryDto>>> Handle(
        SearchInvoicesQuery request,
        CancellationToken cancellationToken
    )
    {
        var invoices = context
            .Invoices.AsNoTracking()
            .Where(invoice => invoice.PropertyId == request.PropertyId);
        if (request.ContractId is { } contractId)
        {
            invoices = invoices.Where(invoice => invoice.ContractId == contractId);
        }
        if (request.Code?.Trim() is { Length: > 0 } code)
        {
            var upper = code.ToUpperInvariant();
            invoices = invoices.Where(invoice => invoice.Code!.ToUpper().Contains(upper));
        }
        if (request.RoomCode?.Trim() is { Length: > 0 } roomCode)
        {
            var upper = roomCode.ToUpperInvariant();
            invoices = invoices.Where(invoice => invoice.RoomCode.ToUpper().Contains(upper));
        }
        if (request.Recipient?.Trim() is { Length: > 0 } recipient)
        {
            var upper = recipient.ToUpperInvariant();
            invoices = invoices.Where(invoice => invoice.RecipientName.ToUpper().Contains(upper));
        }
        if (InvoiceValues.TryParseMonth(request.Month, out var month))
        {
            invoices = invoices.Where(invoice => invoice.Month == month);
        }
        if (request.Status is { } status)
        {
            var parsed = InvoiceValues.ParseStatus(status);
            invoices = invoices.Where(invoice => invoice.Status == parsed);
        }
        if (request.DueFrom is { } from)
        {
            invoices = invoices.Where(invoice => invoice.DueDate >= from);
        }
        if (request.DueTo is { } to)
        {
            invoices = invoices.Where(invoice => invoice.DueDate <= to);
        }
        var page = await invoices
            .OrderByDescending(invoice => invoice.Month)
            .ThenByDescending(invoice => invoice.CodeSequence)
            .ThenBy(invoice => invoice.RoomCode)
            .ThenBy(invoice => invoice.Id)
            .ToPagedResultAsync(
                request,
                invoice => new Row(
                    invoice.Id,
                    invoice.Code,
                    invoice.ContractId,
                    invoice.ContractCode,
                    invoice.RoomId,
                    invoice.RoomCode,
                    invoice.Month,
                    invoice.Status,
                    invoice.RecipientName,
                    invoice.IsSettlement,
                    invoice.IssueDate,
                    invoice.DueDate,
                    invoice.OriginalTotal != null
                        ? invoice.OriginalTotal.Value + invoice.AdjustmentTotal
                        : invoice.Lines.Sum(line => line.Amount),
                    context
                        .PaymentAllocations.Where(allocation => allocation.InvoiceId == invoice.Id)
                        .Sum(allocation => (long?)allocation.Amount)
                        ?? 0,
                    invoice.Version
                ),
                cancellationToken
            );
        if (page.IsFailure)
        {
            return Result<PagedResult<InvoiceSummaryDto>>.Failure(page.Error);
        }
        var value = page.Value;
        var today = BusinessCalendar.Today(timeProvider.GetUtcNow());
        return Result<PagedResult<InvoiceSummaryDto>>.Success(
            new(
                [
                    .. value.Items.Select(row =>
                    {
                        var settled = InvoiceMapping.Settle(
                            row.Status,
                            row.Total,
                            row.Paid,
                            row.DueDate,
                            today
                        );
                        return new InvoiceSummaryDto(
                            row.Id,
                            row.Code,
                            row.ContractId,
                            row.ContractCode,
                            row.RoomId,
                            row.RoomCode,
                            InvoiceValues.MonthCode(row.Month),
                            row.Status.ToCanonicalValue(),
                            row.RecipientName,
                            row.IsSettlement,
                            row.IssueDate,
                            row.DueDate,
                            row.Total,
                            settled.Paid,
                            settled.Outstanding,
                            settled.Status,
                            settled.Overdue,
                            row.Version
                        );
                    }),
                ],
                value.TotalCount,
                value.Page,
                value.PageSize
            )
        );
    }

    private sealed record Row(
        Guid Id,
        string? Code,
        Guid ContractId,
        string ContractCode,
        Guid RoomId,
        string RoomCode,
        DateOnly Month,
        InvoiceStatus Status,
        string RecipientName,
        bool IsSettlement,
        DateOnly? IssueDate,
        DateOnly DueDate,
        long Total,
        long Paid,
        uint Version
    );
}
