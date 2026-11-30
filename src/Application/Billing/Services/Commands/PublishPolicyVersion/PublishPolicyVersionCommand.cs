using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Billing.Services.Commands.PublishPolicyVersion;

/// <summary>Makes a draft version apply from its start month. Two active versions of a series never start in the same month.</summary>
[Audited(AuditAction.PublishPolicyVersion)]
[Authorize(Capabilities.BillingManage, AuthorizationScope.Property)]
public sealed record PublishPolicyVersionCommand(
    Guid PropertyId,
    Guid ServiceId,
    Guid VersionId,
    uint Version
) : IRequest<Result<ServiceChangedDto>>, IPropertyRequest, ITransactionalRequest
{
    public IReadOnlyDictionary<string, Func<ApplicationError>> UniqueConstraints =>
        ServiceConstraintNames.Errors;
}
