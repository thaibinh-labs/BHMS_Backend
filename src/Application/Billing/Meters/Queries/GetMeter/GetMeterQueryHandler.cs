using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Meters.Queries.GetMeter;

public sealed class GetMeterQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetMeterQuery, Result<MeterDto>>
{
    public async Task<Result<MeterDto>> Handle(
        GetMeterQuery request,
        CancellationToken cancellationToken
    )
    {
        var loaded = await context
            .Meters.AsNoTracking()
            .FindInPropertyAsync(request.PropertyId, request.MeterId, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result<MeterDto>.Failure(loaded.Error);
        }
        var meter = loaded.Value;
        var roomIds = meter.Rooms.Select(room => room.RoomId).ToArray();
        var rooms = await context
            .Rooms.AsNoTracking()
            .Where(room => roomIds.Contains(room.Id))
            .OrderBy(room => room.NormalizedCode)
            .Select(room => new MeterRoomDto(room.Id, room.Code.Value))
            .ToListAsync(cancellationToken);
        var readings = await context
            .MeterReadings.AsNoTracking()
            .Where(reading => reading.MeterId == meter.Id)
            .OrderBy(reading => reading.ReadingDate)
            .ThenBy(reading => reading.Value)
            .ThenBy(reading => reading.Created)
            .ToListAsync(cancellationToken);
        var replacedBy = await context
            .Meters.AsNoTracking()
            .Where(candidate => candidate.ReplacesMeterId == meter.Id)
            .Select(candidate => (Guid?)candidate.Id)
            .SingleOrDefaultAsync(cancellationToken);

        return Result<MeterDto>.Success(
            new MeterDto(
                meter.Id,
                meter.PropertyId,
                meter.Code.Value,
                meter.Serial,
                meter.Note,
                meter.Utility.ToCanonicalValue(),
                meter.Utility.Unit(),
                meter.Kind.ToCanonicalValue(),
                meter.Status.ToCanonicalValue(),
                rooms,
                meter.ReplacesMeterId,
                replacedBy,
                readings
                    .Select(reading => new MeterReadingDto(
                        reading.Id,
                        reading.Context.ToCanonicalValue(),
                        reading.ReadingDate,
                        reading.Value,
                        reading.Status.ToCanonicalValue(),
                        reading.Created
                    ))
                    .ToList(),
                meter.Version
            )
        );
    }
}
