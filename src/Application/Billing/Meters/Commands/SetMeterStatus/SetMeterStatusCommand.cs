using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Billing.Meters.Commands.SetMeterStatus;

/// <summary>
/// Stops or resumes using a Meter. A replaced Meter never changes again. Resuming is refused when
/// a covered Room has meanwhile got another active Meter of the same kind and utility.
/// </summary>
[Audited(AuditAction.SetMeterStatus)]
[Authorize(Capabilities.BillingManage, AuthorizationScope.Property)]
public sealed record SetMeterStatusCommand(
    Guid PropertyId,
    Guid MeterId,
    bool IsActive,
    string Reason,
    uint Version
) : IRequest<Result<MeterChangedDto>>, IPropertyRequest, ITransactionalRequest
{
    public IReadOnlyDictionary<string, Func<ApplicationError>> UniqueConstraints =>
        MeterConstraintNames.Errors;
}
