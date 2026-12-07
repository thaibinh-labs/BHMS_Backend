using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Payments;

namespace BHMS_Backend.Application.Payments.Queries.GetPayment;

public sealed class GetPaymentQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetPaymentQuery, Result<PaymentDto>>
{
    public async Task<Result<PaymentDto>> Handle(
        GetPaymentQuery request,
        CancellationToken cancellationToken
    )
    {
        var payment = await context
            .Payments.AsNoTracking()
            .Include(candidate => candidate.Allocations)
            .SingleOrDefaultAsync(
                candidate =>
                    candidate.Id == request.PaymentId && candidate.PropertyId == request.PropertyId,
                cancellationToken
            );
        if (payment is null)
        {
            return Result<PaymentDto>.Failure(PaymentErrors.NotFound(request.PaymentId));
        }
        var invoiceIds = payment.Allocations.Select(allocation => allocation.InvoiceId).ToArray();
        var invoices = await context
            .Invoices.AsNoTracking()
            .Where(invoice => invoiceIds.Contains(invoice.Id))
            .Select(invoice => new
            {
                invoice.Id,
                invoice.Code,
                invoice.RoomCode,
            })
            .ToDictionaryAsync(invoice => invoice.Id, cancellationToken);
        var contractCode = payment.ContractId is { } contractId
            ? await context
                .Contracts.AsNoTracking()
                .Where(contract => contract.Id == contractId)
                .Select(contract => contract.Code)
                .SingleAsync(cancellationToken)
            : null;
        return Result<PaymentDto>.Success(
            new(
                payment.Id,
                payment.Code,
                payment.ContractId,
                contractCode,
                payment.Amount,
                payment.Allocated,
                payment.Unallocated,
                payment.PaymentDate,
                payment.Method.ToCanonicalValue(),
                payment.Reference,
                payment.Note,
                [
                    .. payment
                        .Allocations.OrderBy(allocation => allocation.CreatedAt)
                        .Select(allocation => new PaymentAllocationDto(
                            allocation.InvoiceId,
                            invoices[allocation.InvoiceId].Code,
                            invoices[allocation.InvoiceId].RoomCode,
                            allocation.Amount,
                            allocation.CreatedAt
                        )),
                ],
                payment.Created,
                payment.Version
            )
        );
    }
}
