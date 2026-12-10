using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Payments;

namespace BHMS_Backend.Application.Payments.Queries.GetPaymentTotals;

public sealed class GetPaymentTotalsQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetPaymentTotalsQuery, Result<PaymentTotalsDto>>
{
    public async Task<Result<PaymentTotalsDto>> Handle(
        GetPaymentTotalsQuery request,
        CancellationToken cancellationToken
    )
    {
        var rows = await context
            .Payments.AsNoTracking()
            .Apply(request)
            .Where(payment => payment.VoidedAt == null)
            .GroupBy(payment => payment.Method)
            .Select(group => new
            {
                group.Key,
                Count = group.Count(),
                Sum = group.Sum(payment =>
                    payment.Amount - payment.Refunds.Sum(refund => refund.Amount)
                ),
            })
            .ToListAsync(cancellationToken);
        long Of(PaymentMethod method) => rows.Where(row => row.Key == method).Sum(row => row.Sum);
        return Result<PaymentTotalsDto>.Success(
            new(
                rows.Sum(row => row.Count),
                rows.Sum(row => row.Sum),
                Of(PaymentMethod.Cash),
                Of(PaymentMethod.BankTransfer)
            )
        );
    }
}
