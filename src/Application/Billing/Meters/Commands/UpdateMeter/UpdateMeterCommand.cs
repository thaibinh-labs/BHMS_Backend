using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Billing.Meters.Commands.UpdateMeter;

/// <summary>Changes the code, serial and note. Utility, kind and coverage never change.</summary>
[Audited(AuditAction.UpdateMeter)]
[Authorize(Capabilities.BillingManage, AuthorizationScope.Property)]
public sealed record UpdateMeterCommand(
    Guid PropertyId,
    Guid MeterId,
    string Code,
    string? Serial,
    string? Note,
    uint Version
) : IRequest<Result<MeterChangedDto>>, IPropertyRequest, ITransactionalRequest
{
    public IReadOnlyDictionary<string, Func<ApplicationError>> UniqueConstraints =>
        MeterConstraintNames.Errors;
}
