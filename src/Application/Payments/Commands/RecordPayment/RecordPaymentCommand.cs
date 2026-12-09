using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Payments.Commands.RecordPayment;

/// <summary>
/// Records money received, optionally setting parts of it against issued invoices at once.
/// What is not allocated stays on the payment for a later allocation.
/// </summary>
[Audited(AuditAction.RecordPayment)]
[Authorize(Capabilities.PaymentRecord, AuthorizationScope.Property)]
public sealed record RecordPaymentCommand(
    Guid PropertyId,
    Guid? ContractId,
    long Amount,
    DateOnly PaymentDate,
    string Method,
    string? Reference,
    string? Note,
    IReadOnlyList<AllocationInput> Allocations
) : IRequest<Result<PaymentChangedDto>>, IPropertyRequest, ITransactionalRequest, IPaymentDetails
{
    public IReadOnlyDictionary<string, Func<ApplicationError>> UniqueConstraints =>
        PaymentConstraintNames.Errors;
}
