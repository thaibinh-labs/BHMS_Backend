using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Billing.Services.Commands.UpdateService;

/// <summary>Renames a service. Its code and category never change.</summary>
[Audited(AuditAction.UpdateService)]
[Authorize(Capabilities.BillingManage, AuthorizationScope.Property)]
public sealed record UpdateServiceCommand(
    Guid PropertyId,
    Guid ServiceId,
    string Name,
    uint Version
) : IRequest<Result<ServiceChangedDto>>, IPropertyRequest, ITransactionalRequest
{
    public IReadOnlyDictionary<string, Func<ApplicationError>> UniqueConstraints =>
        ServiceConstraintNames.Errors;
}
