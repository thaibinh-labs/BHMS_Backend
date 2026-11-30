using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Meters;

internal static class MeterQueries
{
    /// <summary>Loads a Meter tracked with its coverage, found only under the route Property.</summary>
    internal static async Task<Result<Meter>> FindInPropertyAsync(
        this IQueryable<Meter> meters,
        Guid propertyId,
        Guid meterId,
        CancellationToken cancellationToken
    )
    {
        var meter = await meters
            .Include(candidate => candidate.Rooms)
            .SingleOrDefaultAsync(
                candidate => candidate.Id == meterId && candidate.PropertyId == propertyId,
                cancellationToken
            );
        return meter is null
            ? Result<Meter>.Failure(
                ApplicationErrors.NotFound(
                    ResourceNames.Meter,
                    meterId,
                    AuditReasonCode.TargetNotFound
                )
            )
            : Result<Meter>.Success(meter);
    }

    /// <summary>
    /// The latest official reading of a Meter. Values never fall over time, so the highest value
    /// breaks a tie between readings of the same day.
    /// </summary>
    internal static Task<MeterReading?> LatestOfficialAsync(
        this IQueryable<MeterReading> readings,
        Guid meterId,
        CancellationToken cancellationToken
    ) =>
        readings
            .Where(reading =>
                reading.MeterId == meterId && reading.Status == ReadingStatus.Official
            )
            .OrderByDescending(reading => reading.ReadingDate)
            .ThenByDescending(reading => reading.Value)
            .FirstOrDefaultAsync(cancellationToken);

    internal static MeterChangedDto ToChangedDto(this Meter meter) =>
        new(
            meter.Id,
            meter.PropertyId,
            meter.Code.Value,
            meter.Status.ToCanonicalValue(),
            meter.Version
        );
}
