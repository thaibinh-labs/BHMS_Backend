using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Billing.Meters.Commands.ReplaceMeter;

/// <summary>
/// Replaces an active Meter on one day: the old Meter gets its final reading and becomes
/// replaced, and a new Meter with the same utility, kind and coverage starts with its own first
/// reading. Returns the new Meter.
/// </summary>
[Audited(AuditAction.ReplaceMeter)]
[Authorize(Capabilities.BillingManage, AuthorizationScope.Property)]
public sealed record ReplaceMeterCommand(
    Guid PropertyId,
    Guid MeterId,
    string Code,
    DateOnly ReplacementDate,
    long FinalReadingValue,
    long InitialReadingValue,
    string Reason,
    uint Version,
    string? Serial = null,
    string? Note = null
) : IRequest<Result<MeterChangedDto>>, IPropertyRequest, ITransactionalRequest
{
    public IReadOnlyDictionary<string, Func<ApplicationError>> UniqueConstraints =>
        MeterConstraintNames.Errors;
}
