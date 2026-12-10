using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Payments;

namespace BHMS_Backend.Application.Payments.Queries.SearchPayments;

public sealed class SearchPaymentsQueryHandler(IApplicationDbContext context)
    : IRequestHandler<SearchPaymentsQuery, Result<PagedResult<PaymentSummaryRowDto>>>
{
    public async Task<Result<PagedResult<PaymentSummaryRowDto>>> Handle(
        SearchPaymentsQuery request,
        CancellationToken cancellationToken
    )
    {
        var page = await context
            .Payments.AsNoTracking()
            .Apply(request)
            .OrderByDescending(payment => payment.PaymentDate)
            .ThenByDescending(payment => payment.CodeSequence)
            .ToPagedResultAsync(
                request,
                payment => new Row(
                    payment.Id,
                    payment.Code,
                    payment.ContractId,
                    payment.Amount,
                    payment.VoidedAt != null
                        ? 0
                        : payment.Amount
                            - payment.Allocations.Sum(allocation => allocation.Amount)
                            - payment.Refunds.Sum(refund => refund.Amount),
                    payment.PaymentDate,
                    payment.Method,
                    payment.Reference,
                    payment.VoidedAt != null,
                    payment.Refunds.Sum(refund => refund.Amount)
                ),
                cancellationToken
            );
        if (page.IsFailure)
        {
            return Result<PagedResult<PaymentSummaryRowDto>>.Failure(page.Error);
        }
        var value = page.Value;
        var contractIds = value
            .Items.Where(row => row.ContractId is not null)
            .Select(row => row.ContractId!.Value)
            .Distinct()
            .ToArray();
        var codes = await context
            .Contracts.AsNoTracking()
            .Where(contract => contractIds.Contains(contract.Id))
            .ToDictionaryAsync(
                contract => contract.Id,
                contract => contract.Code,
                cancellationToken
            );
        return Result<PagedResult<PaymentSummaryRowDto>>.Success(
            new(
                [
                    .. value.Items.Select(row => new PaymentSummaryRowDto(
                        row.Id,
                        row.Code,
                        row.ContractId,
                        row.ContractId is { } id ? codes.GetValueOrDefault(id) : null,
                        row.Amount,
                        row.Unallocated,
                        row.PaymentDate,
                        row.Method.ToCanonicalValue(),
                        row.Reference,
                        PaymentValues
                            .StatusOf(row.Voided, row.Amount, row.Refunded)
                            .ToCanonicalValue()
                    )),
                ],
                value.TotalCount,
                value.Page,
                value.PageSize
            )
        );
    }

    private sealed record Row(
        Guid Id,
        string Code,
        Guid? ContractId,
        long Amount,
        long Unallocated,
        DateOnly PaymentDate,
        PaymentMethod Method,
        string? Reference,
        bool Voided,
        long Refunded
    );
}
