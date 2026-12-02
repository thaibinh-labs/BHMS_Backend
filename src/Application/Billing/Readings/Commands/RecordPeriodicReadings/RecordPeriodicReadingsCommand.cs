using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Billing.Readings.Commands.RecordPeriodicReadings;

public sealed record PeriodicReadingInput(Guid MeterId, DateOnly ReadingDate, long Value);

public sealed record RecordedReadingDto(Guid MeterId, Guid ReadingId);

public sealed record RejectedReadingDto(Guid MeterId, string Reason, string Message);

public sealed record PeriodicReadingsResultDto(
    IReadOnlyList<RecordedReadingDto> Recorded,
    IReadOnlyList<RejectedReadingDto> Rejected
);

/// <summary>
/// Records the periodic readings of an open period in bulk. Valid rows are saved together; each
/// invalid row comes back with its Meter and reason, and never blocks the others.
/// </summary>
[Audited(AuditAction.RecordPeriodicReadings)]
[Authorize(Capabilities.BillingManage, AuthorizationScope.Property)]
public sealed record RecordPeriodicReadingsCommand(
    Guid PropertyId,
    Guid BillingPeriodId,
    IReadOnlyList<PeriodicReadingInput> Readings
) : IRequest<Result<PeriodicReadingsResultDto>>, IPropertyRequest, ITransactionalRequest
{
    public const int MaxRows = 500;

    public IReadOnlyDictionary<string, Func<ApplicationError>> UniqueConstraints =>
        new Dictionary<string, Func<ApplicationError>>
        {
            [ReadingConstraintNames.OnePeriodicPerPeriod] = ReadingErrors.AlreadyRecorded,
        };
}
