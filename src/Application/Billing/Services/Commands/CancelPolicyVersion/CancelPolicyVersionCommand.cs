using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Billing.Services.Commands.CancelPolicyVersion;

/// <summary>Cancels an active version nothing has used yet, with a reason. A period then uses the version before it.</summary>
[Audited(AuditAction.CancelPolicyVersion)]
[Authorize(Capabilities.BillingManage, AuthorizationScope.Property)]
public sealed record CancelPolicyVersionCommand(
    Guid PropertyId,
    Guid ServiceId,
    Guid VersionId,
    string Reason,
    uint Version
) : IRequest<Result<ServiceChangedDto>>, IPropertyRequest, ITransactionalRequest
{
    public IReadOnlyDictionary<string, Func<ApplicationError>> UniqueConstraints =>
        ServiceConstraintNames.Errors;
}
