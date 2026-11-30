using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Billing.Services.Commands.CreatePolicySeries;

/// <summary>Adds another price series to a service, for example a lower price some Contracts get.</summary>
[Audited(AuditAction.CreatePolicySeries)]
[Authorize(Capabilities.BillingManage, AuthorizationScope.Property)]
public sealed record CreatePolicySeriesCommand(
    Guid PropertyId,
    Guid ServiceId,
    string Name,
    string Timing
) : IRequest<Result<ServiceChangedDto>>, IPropertyRequest, ITransactionalRequest
{
    public IReadOnlyDictionary<string, Func<ApplicationError>> UniqueConstraints =>
        ServiceConstraintNames.Errors;
}
