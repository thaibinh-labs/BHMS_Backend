using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Billing.Services.Commands.UpdatePolicyVersion;

/// <summary>Changes a draft or active price version. Changing an active one needs a reason. A version a finalized charge or an issued line uses never changes (DEC-088).</summary>
[Audited(AuditAction.UpdatePolicyVersion)]
[Authorize(Capabilities.BillingManage, AuthorizationScope.Property)]
public sealed record UpdatePolicyVersionCommand(
    Guid PropertyId,
    Guid ServiceId,
    Guid VersionId,
    string StartMonth,
    string Method,
    long? UnitPrice,
    long? FixedAmount,
    string? Note,
    uint Version,
    string? Reason = null
) : IRequest<Result<ServiceChangedDto>>, IPropertyRequest, ITransactionalRequest
{
    public IReadOnlyDictionary<string, Func<ApplicationError>> UniqueConstraints =>
        ServiceConstraintNames.Errors;
}
