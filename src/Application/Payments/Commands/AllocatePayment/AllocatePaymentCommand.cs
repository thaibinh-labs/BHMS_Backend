using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Payments.Commands.AllocatePayment;

/// <summary>Sets more of a payment's unallocated money against issued invoices.</summary>
[Audited(AuditAction.AllocatePayment)]
[Authorize(Capabilities.PaymentRecord, AuthorizationScope.Property)]
public sealed record AllocatePaymentCommand(
    Guid PropertyId,
    Guid PaymentId,
    IReadOnlyList<AllocationInput> Allocations,
    uint Version
) : IRequest<Result<PaymentChangedDto>>, IPropertyRequest, ITransactionalRequest;
