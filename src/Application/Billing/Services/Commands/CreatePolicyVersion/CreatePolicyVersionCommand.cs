using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Billing.Services.Commands.CreatePolicyVersion;

/// <summary>Adds a draft price version to a series, starting in a month. Publishing makes it apply.</summary>
[Audited(AuditAction.CreatePolicyVersion)]
[Authorize(Capabilities.BillingManage, AuthorizationScope.Property)]
public sealed record CreatePolicyVersionCommand(
    Guid PropertyId,
    Guid ServiceId,
    Guid SeriesId,
    string StartMonth,
    string Method,
    long? UnitPrice,
    long? FixedAmount,
    string? Note
) : IRequest<Result<ServiceChangedDto>>, IPropertyRequest, ITransactionalRequest
{
    public IReadOnlyDictionary<string, Func<ApplicationError>> UniqueConstraints =>
        ServiceConstraintNames.Errors;
}
