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
            meters = meters.Where(meter => meter.RoomId == roomId);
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
        var readings = context.MeterReadings.AsNoTracking();
        var rows =
            from meter in meters
            join room in context.Rooms.AsNoTracking() on meter.RoomId equals room.Id
            select new { Meter = meter, RoomCode = room.Code };
        return await rows.OrderBy(row => row.Meter.NormalizedCode)
            .ThenBy(row => row.Meter.Id)
            .ToPagedResultAsync(
                request,
                row => new MeterSummaryDto(
                    row.Meter.Id,
                    row.Meter.Code.Value,
                    row.Meter.Serial,
                    row.Meter.Utility.ToCanonicalValue(),
                    row.Meter.Utility.Unit(),
                    row.Meter.Status.ToCanonicalValue(),
                    row.Meter.RoomId,
                    row.RoomCode.Value,
                    readings
                        .Where(reading =>
                            reading.MeterId == row.Meter.Id
                            && reading.Status == ReadingStatus.Official
                        )
                        .OrderByDescending(reading => reading.ReadingDate)
                        .ThenByDescending(reading => reading.Value)
                        .Select(reading => (DateOnly?)reading.ReadingDate)
                        .FirstOrDefault(),
                    readings
                        .Where(reading =>
                            reading.MeterId == row.Meter.Id
                            && reading.Status == ReadingStatus.Official
                        )
                        .OrderByDescending(reading => reading.ReadingDate)
                        .ThenByDescending(reading => reading.Value)
                        .Select(reading => (long?)reading.Value)
                        .FirstOrDefault(),
                    row.Meter.Version
                ),
                cancellationToken
            );
    }
}
