using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Billing.Services.Commands.SetDefaultPolicySeries;

/// <summary>Makes a series the default of its service; the previous default stops being it.</summary>
[Audited(AuditAction.SetDefaultPolicySeries)]
[Authorize(Capabilities.BillingManage, AuthorizationScope.Property)]
public sealed record SetDefaultPolicySeriesCommand(
    Guid PropertyId,
    Guid ServiceId,
    Guid SeriesId,
    uint Version
) : IRequest<Result<ServiceChangedDto>>, IPropertyRequest, ITransactionalRequest
{
    public IReadOnlyDictionary<string, Func<ApplicationError>> UniqueConstraints =>
        ServiceConstraintNames.Errors;
}
