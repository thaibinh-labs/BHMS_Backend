using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Payments.Commands.ReversePaymentAllocation;

/// <summary>Undoes one allocation of a payment; the money becomes unallocated again.</summary>
[Audited(AuditAction.ReversePaymentAllocation)]
[Authorize(Capabilities.PaymentCorrect, AuthorizationScope.Property)]
public sealed record ReversePaymentAllocationCommand(
    Guid PropertyId,
    Guid PaymentId,
    Guid AllocationId,
    string Reason,
    uint Version
) : IRequest<Result<PaymentChangedDto>>, IPropertyRequest, ITransactionalRequest;
