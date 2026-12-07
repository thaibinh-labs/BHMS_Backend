using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Payments.Commands.RefundPayment;

/// <summary>Pays back part of the money a payment still holds unallocated.</summary>
[Audited(AuditAction.RefundPayment)]
[Authorize(Capabilities.PaymentCorrect, AuthorizationScope.Property)]
public sealed record RefundPaymentCommand(
    Guid PropertyId,
    Guid PaymentId,
    long Amount,
    DateOnly RefundDate,
    string Method,
    string? Reference,
    string Reason,
    uint Version
) : IRequest<Result<PaymentChangedDto>>, IPropertyRequest, ITransactionalRequest;
