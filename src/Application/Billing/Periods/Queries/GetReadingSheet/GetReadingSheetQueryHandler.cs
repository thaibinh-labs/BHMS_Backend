using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Periods.Queries.GetReadingSheet;

public sealed class GetReadingSheetQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetReadingSheetQuery, Result<ReadingSheetDto>>
{
    public async Task<Result<ReadingSheetDto>> Handle(
        GetReadingSheetQuery request,
        CancellationToken cancellationToken
    )
    {
        var loaded = await context
            .BillingPeriods.AsNoTracking()
            .FindInPropertyAsync(request.PropertyId, request.BillingPeriodId, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result<ReadingSheetDto>.Failure(loaded.Error);
        }
        var period = loaded.Value;
        var required = await context.RequiredMeterIdsAsync(period, cancellationToken);
        var meters = await context
            .Meters.AsNoTracking()
            .Where(meter =>
                meter.PropertyId == request.PropertyId && meter.Status == MeterStatus.Active
            )
            .OrderBy(meter => meter.NormalizedCode)
            .ToListAsync(cancellationToken);
        var meterIds = meters.Select(meter => meter.Id).ToArray();
        var roomIds = meters.Select(meter => meter.RoomId).ToArray();
        var roomCodes = await context
            .Rooms.AsNoTracking()
            .Where(room => roomIds.Contains(room.Id))
            .Select(room => new { room.Id, room.Code })
            .ToDictionaryAsync(room => room.Id, cancellationToken);
        var readings = await context
            .MeterReadings.AsNoTracking()
            .Where(reading =>
                meterIds.Contains(reading.MeterId)
                && reading.Status == ReadingStatus.Official
                && reading.ReadingDate <= period.ReadingWindowEnd
            )
            .ToListAsync(cancellationToken);

        // A Meter installed after the period end is not part of it (DEC-093).
        var rows = meters
            .Where(meter => ChargeCalculator.ServesPeriod(period, meter.Id, readings))
            .Select(meter =>
            {
                var own = readings.Where(reading => reading.MeterId == meter.Id).ToList();
                var current = own.SingleOrDefault(reading =>
                    reading.Context == ReadingContext.Periodic
                    && reading.BillingPeriodId == period.Id
                );
                var previous = own.Where(reading => reading != current)
                    .Where(reading => current is null || reading.ReadingDate <= current.ReadingDate)
                    .OrderByDescending(reading => reading.ReadingDate)
                    .ThenByDescending(reading => reading.Value)
                    .FirstOrDefault();
                return new ReadingSheetRowDto(
                    meter.Id,
                    meter.Code.Value,
                    meter.Utility.ToCanonicalValue(),
                    meter.Utility.Unit(),
                    meter.RoomId,
                    roomCodes[meter.RoomId].Code.Value,
                    required.Contains(meter.Id),
                    previous?.ReadingDate,
                    previous?.Value,
                    current?.Id,
                    current?.ReadingDate,
                    current?.Value,
                    current is null || previous is null ? null : current.Value - previous.Value
                );
            })
            .ToList();
        return Result<ReadingSheetDto>.Success(
            new ReadingSheetDto(
                period.ToDto(),
                rows.Count(row => row.Required && row.ReadingId is null),
                rows
            )
        );
    }
}
