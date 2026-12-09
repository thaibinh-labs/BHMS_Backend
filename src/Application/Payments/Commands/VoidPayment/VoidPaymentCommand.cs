using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Payments.Commands.VoidPayment;

/// <summary>The payment that takes the place of a voided one: same Contract, new details.</summary>
public sealed record ReplacementPayment(
    long Amount,
    DateOnly PaymentDate,
    string Method,
    string? Reference,
    string? Note,
    IReadOnlyList<AllocationInput> Allocations
) : IPaymentDetails;

/// <summary>
/// Voids a wrongly recorded payment: its allocations are reversed and it counts for nothing.
/// A replacement can be recorded in the same step. A refunded payment cannot be voided.
/// </summary>
[Audited(AuditAction.VoidPayment)]
[Authorize(Capabilities.PaymentCorrect, AuthorizationScope.Property)]
public sealed record VoidPaymentCommand(
    Guid PropertyId,
    Guid PaymentId,
    string Reason,
    uint Version,
    ReplacementPayment? Replacement
) : IRequest<Result<PaymentChangedDto>>, IPropertyRequest, ITransactionalRequest
{
    public IReadOnlyDictionary<string, Func<ApplicationError>> UniqueConstraints =>
        PaymentConstraintNames.Errors;
}
