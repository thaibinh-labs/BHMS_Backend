using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Meters.Queries.SearchMeters;

public sealed class SearchMetersQueryHandler(IApplicationDbContext context)
    : IRequestHandler<SearchMetersQuery, Result<PagedResult<MeterSummaryDto>>>
{
    public async Task<Result<PagedResult<MeterSummaryDto>>> Handle(
        SearchMetersQuery request,
        CancellationToken cancellationToken
    )
    {
        // Scope first, so filters, totalCount and paging only ever see this Property's Meters.
        var meters = context.Meters.AsNoTracking().Where(m => m.PropertyId == request.PropertyId);
        if (!string.IsNullOrWhiteSpace(request.Code))
        {
            var code = request.Code.Trim().ToUpperInvariant();
            meters = meters.Where(meter => meter.NormalizedCode.Contains(code));
        }
        if (!string.IsNullOrWhiteSpace(request.Serial))
        {
            var serial = request.Serial.Trim().ToUpperInvariant();
            meters = meters.Where(meter =>
                meter.NormalizedSerial != null && meter.NormalizedSerial.Contains(serial)
            );
        }
        if (request.RoomId is { } roomId)
        {
            meters = meters.Where(meter => meter.Rooms.Any(room => room.RoomId == roomId));
        }
        if (request.Utility is { } utilityValue)
        {
            var utility = MeterValueExtensions.ParseUtility(utilityValue);
            meters = meters.Where(meter => meter.Utility == utility);
        }
        if (request.Status is { } statusValue)
        {
            var status = MeterValueExtensions.ParseStatus(statusValue);
            meters = meters.Where(meter => meter.Status == status);
        }
        var rooms = context.Rooms.AsNoTracking();
        var readings = context.MeterReadings.AsNoTracking();
        return await meters
            .OrderBy(meter => meter.NormalizedCode)
            .ThenBy(meter => meter.Id)
            .ToPagedResultAsync(
                request,
                meter => new MeterSummaryDto(
                    meter.Id,
                    meter.Code.Value,
                    meter.Serial,
                    meter.Utility.ToCanonicalValue(),
                    meter.Utility.Unit(),
                    meter.Kind.ToCanonicalValue(),
                    meter.Status.ToCanonicalValue(),
                    meter
                        .Rooms.Join(
                            rooms,
                            covered => covered.RoomId,
                            room => room.Id,
                            (covered, room) => room
                        )
                        .OrderBy(room => room.NormalizedCode)
                        .Select(room => new MeterRoomDto(room.Id, room.Code.Value))
                        .ToList(),
                    readings
                        .Where(reading =>
                            reading.MeterId == meter.Id && reading.Status == ReadingStatus.Official
                        )
                        .OrderByDescending(reading => reading.ReadingDate)
                        .ThenByDescending(reading => reading.Value)
                        .Select(reading => (DateOnly?)reading.ReadingDate)
                        .FirstOrDefault(),
                    readings
                        .Where(reading =>
                            reading.MeterId == meter.Id && reading.Status == ReadingStatus.Official
                        )
                        .OrderByDescending(reading => reading.ReadingDate)
                        .ThenByDescending(reading => reading.Value)
                        .Select(reading => (long?)reading.Value)
                        .FirstOrDefault(),
                    meter.Version
                ),
                cancellationToken
            );
    }
}
