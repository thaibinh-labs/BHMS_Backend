using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Billing.Readings.Commands.CorrectMeterReading;

/// <summary>
/// Corrects an official periodic reading of an open period with a new reading and a reason. The
/// old reading stays, superseded, so the history is kept.
/// </summary>
[Audited(AuditAction.CorrectMeterReading)]
[Authorize(Capabilities.BillingManage, AuthorizationScope.Property)]
public sealed record CorrectMeterReadingCommand(
    Guid PropertyId,
    Guid MeterReadingId,
    DateOnly ReadingDate,
    long Value,
    string Reason
) : IRequest<Result<MeterReadingRowDto>>, IPropertyRequest, ITransactionalRequest
{
    public IReadOnlyDictionary<string, Func<ApplicationError>> UniqueConstraints =>
        new Dictionary<string, Func<ApplicationError>>
        {
            [ReadingConstraintNames.OnePeriodicPerPeriod] = ReadingErrors.AlreadyRecorded,
        };
}
