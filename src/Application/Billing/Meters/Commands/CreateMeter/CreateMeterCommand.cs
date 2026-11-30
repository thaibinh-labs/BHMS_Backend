using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Billing.Meters.Commands.CreateMeter;

/// <summary>
/// Creates an active Meter with its initial reading. The initial reading is the baseline for every
/// later consumption, including Contracts that started before the Meter existed.
/// </summary>
[Audited(AuditAction.CreateMeter)]
[Authorize(Capabilities.BillingManage, AuthorizationScope.Property)]
public sealed record CreateMeterCommand(
    Guid PropertyId,
    string Code,
    string Utility,
    string Kind,
    IReadOnlyList<Guid> RoomIds,
    DateOnly InitialReadingDate,
    long InitialReadingValue,
    string? Serial = null,
    string? Note = null
) : IRequest<Result<MeterChangedDto>>, IPropertyRequest, ITransactionalRequest
{
    public IReadOnlyDictionary<string, Func<ApplicationError>> UniqueConstraints =>
        MeterConstraintNames.Errors;
}
