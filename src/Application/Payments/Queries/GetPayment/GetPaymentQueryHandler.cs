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
            .Include(candidate => candidate.Refunds)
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
        var replacedBy = await context
            .Payments.AsNoTracking()
            .Where(candidate => candidate.ReplacesPaymentId == payment.Id)
            .Select(candidate => (Guid?)candidate.Id)
            .FirstOrDefaultAsync(cancellationToken);
        var reversed = payment
            .Allocations.Where(allocation => allocation.ReversesAllocationId is not null)
            .Select(allocation => allocation.ReversesAllocationId!.Value)
            .ToHashSet();
        return Result<PaymentDto>.Success(
            new(
                payment.Id,
                payment.Code,
                payment.ContractId,
                contractCode,
                payment.Amount,
                payment.Allocated,
                payment.Refunded,
                payment.Unallocated,
                payment.PaymentDate,
                payment.Method.ToCanonicalValue(),
                payment.Reference,
                payment.Note,
                payment.Status.ToCanonicalValue(),
                payment.VoidedAt,
                payment.VoidReason,
                payment.ReplacesPaymentId,
                replacedBy,
                [
                    .. payment
                        .Allocations.OrderBy(allocation => allocation.CreatedAt)
                        .Select(allocation => new PaymentAllocationDto(
                            allocation.Id,
                            allocation.InvoiceId,
                            invoices[allocation.InvoiceId].Code,
                            invoices[allocation.InvoiceId].RoomCode,
                            allocation.Amount,
                            allocation.ReversesAllocationId,
                            reversed.Contains(allocation.Id),
                            allocation.Reason,
                            allocation.CreatedAt
                        )),
                ],
                [
                    .. payment
                        .Refunds.OrderBy(refund => refund.CreatedAt)
                        .Select(refund => new PaymentRefundDto(
                            refund.Id,
                            refund.Amount,
                            refund.RefundDate,
                            refund.Method.ToCanonicalValue(),
                            refund.Reference,
                            refund.Reason,
                            refund.CreatedAt
                        )),
                ],
                payment.Created,
                payment.Version
            )
        );
    }
}
