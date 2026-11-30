using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Billing.Services.Commands.UpdatePolicySeries;

/// <summary>Renames a price series. Its timing never changes.</summary>
[Audited(AuditAction.UpdatePolicySeries)]
[Authorize(Capabilities.BillingManage, AuthorizationScope.Property)]
public sealed record UpdatePolicySeriesCommand(
    Guid PropertyId,
    Guid ServiceId,
    Guid SeriesId,
    string Name,
    uint Version
) : IRequest<Result<ServiceChangedDto>>, IPropertyRequest, ITransactionalRequest
{
    public IReadOnlyDictionary<string, Func<ApplicationError>> UniqueConstraints =>
        ServiceConstraintNames.Errors;
}
