using BHMS_Backend.Application.Billing.Messages;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Readings;

/// <summary>One Meter value given at a move-in or a move-out.</summary>
public sealed record HandoverReadingInput(Guid MeterId, long Value);

/// <summary>A Meter a handover needs, with its latest official reading for the screen.</summary>
public sealed record HandoverMeterDto(
    Guid MeterId,
    string Code,
    string Utility,
    string Unit,
    string Kind,
    DateOnly? LatestReadingDate,
    long? LatestValue
);

/// <summary>
/// The Meter readings a Contract records when its Occupants move in or out (MG-03 section 15.1).
/// A move-in needs every active Room Meter of the Room; a move-out every active Meter covering
/// it, master Meters included. A Room without Meters needs none.
/// </summary>
internal static class HandoverReadings
{
    public const string Field = "Readings";

    internal static async Task<List<HandoverMeterDto>> RequiredAsync(
        IApplicationDbContext context,
        Guid roomId,
        bool moveIn,
        CancellationToken cancellationToken
    )
    {
        var covered = context.MeterRooms.Where(room =>
            room.IsActive && room.RoomId == roomId && (!moveIn || room.Kind == MeterKind.Room)
        );
        var meters = await context
            .Meters.AsNoTracking()
            .Where(meter => covered.Any(room => room.MeterId == meter.Id))
            .OrderBy(meter => meter.NormalizedCode)
            .ToListAsync(cancellationToken);
        var ids = meters.Select(meter => meter.Id).ToArray();
        var latest = await context
            .MeterReadings.AsNoTracking()
            .Where(reading =>
                ids.Contains(reading.MeterId) && reading.Status == ReadingStatus.Official
            )
            .GroupBy(reading => reading.MeterId)
            .Select(group =>
                group
                    .OrderByDescending(reading => reading.ReadingDate)
                    .ThenByDescending(reading => reading.Value)
                    .First()
            )
            .ToDictionaryAsync(reading => reading.MeterId, cancellationToken);
        return meters
            .Select(meter =>
            {
                var last = latest.GetValueOrDefault(meter.Id);
                return new HandoverMeterDto(
                    meter.Id,
                    meter.Code.Value,
                    meter.Utility.ToCanonicalValue(),
                    meter.Utility.Unit(),
                    meter.Kind.ToCanonicalValue(),
                    last?.ReadingDate,
                    last?.Value
                );
            })
            .ToList();
    }

    /// <summary>
    /// Checks the given values against the Meters the handover needs and adds one reading each,
    /// for the caller to save with the Contract change. Nothing is added when any check fails.
    /// </summary>
    internal static async Task<Result> RecordAsync(
        IApplicationDbContext context,
        Guid propertyId,
        Guid contractId,
        Guid roomId,
        bool moveIn,
        DateOnly date,
        IReadOnlyList<HandoverReadingInput>? given,
        DateOnly today,
        CancellationToken cancellationToken
    )
    {
        var required = await RequiredAsync(context, roomId, moveIn, cancellationToken);
        var values = given ?? [];
        var requiredIds = required.Select(meter => meter.MeterId).ToHashSet();
        if (
            values.Count != required.Count
            || values.Select(row => row.MeterId).Distinct().Count() != values.Count
            || values.Any(row => !requiredIds.Contains(row.MeterId))
        )
        {
            return Fail(
                MessageText.Format(
                    BillingMessages.HandoverReadingsMismatch,
                    required.Count == 0 ? "-" : string.Join(", ", required.Select(m => m.Code))
                )
            );
        }
        if (required.Count == 0)
        {
            return Result.Success();
        }
        var finalized = await context
            .BillingPeriods.AsNoTracking()
            .Where(period =>
                period.PropertyId == propertyId
                && period.Status == BillingPeriodStatus.Finalized
                && period.StartDate <= date
                && period.EndDate >= date
            )
            .Select(period => period.Code)
            .FirstOrDefaultAsync(cancellationToken);
        if (finalized is not null)
        {
            return Result.Failure(
                ApplicationErrors.Lifecycle(
                    MessageText.Format(BillingMessages.HandoverInFinalizedPeriod, finalized),
                    AuditReasonCode.BillingPeriodLifecycleConflict
                )
            );
        }

        var readings = new List<MeterReading>();
        foreach (var meter in required)
        {
            var value = values.Single(row => row.MeterId == meter.MeterId).Value;
            // A move-in on the day of a move-out continues from the same index.
            var counterpart = await context
                .MeterReadings.AsNoTracking()
                .Where(reading =>
                    reading.MeterId == meter.MeterId
                    && reading.Status == ReadingStatus.Official
                    && reading.ReadingDate == date
                    && reading.Context == (moveIn ? ReadingContext.MoveOut : ReadingContext.MoveIn)
                )
                .Select(reading => (long?)reading.Value)
                .FirstOrDefaultAsync(cancellationToken);
            if (counterpart is { } same && same != value)
            {
                return Fail(
                    MessageText.Format(BillingMessages.HandoverValueMismatch, meter.Code, same)
                );
            }
            var (previous, next) = await context.MeterReadings.NeighboursAsync(
                meter.MeterId,
                date,
                null,
                cancellationToken
            );
            if (ReadingChecks.Problem(date, value, previous, next) is { } problem)
            {
                return Fail(
                    MessageText.Format(
                        BillingMessages.HandoverReadingProblem,
                        meter.Code,
                        problem.Message
                    )
                );
            }
            readings.Add(
                MeterReading.RecordHandover(
                    meter.MeterId,
                    contractId,
                    moveIn,
                    date,
                    value,
                    previous,
                    next,
                    today
                )
            );
        }
        context.MeterReadings.AddRange(readings);
        return Result.Success();
    }

    private static Result Fail(string message) =>
        Result.Failure(ApplicationErrors.Validation(Field, message));
}
