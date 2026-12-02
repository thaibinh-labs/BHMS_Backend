namespace BHMS_Backend.Domain.Billing;

/// <summary>A stay of one Occupant: the first day there, and the first day no longer there.</summary>
public sealed record ChargeStay(DateOnly Start, DateOnly? End);

/// <summary>What the calculator needs to know about one Contract in a period.</summary>
public sealed record ChargeContract(
    Guid ContractId,
    Guid RoomId,
    DateOnly? ChargeStart,
    DateOnly? ActualEndDate,
    IReadOnlyList<ChargeStay> Stays
)
{
    /// <summary>The day the Occupants moved in; null when nobody did.</summary>
    public DateOnly? MovedInOn => Stays.Count == 0 ? null : Stays.Min(stay => stay.Start);
}

/// <summary>The series and version a Contract uses for one arrears service in the period.</summary>
public sealed record ChargePolicy(
    Guid ServiceId,
    ServiceCategory Category,
    Guid? SeriesId,
    ServicePolicyVersion? Version,
    bool NotApplicable
);

/// <summary>One step of a metered charge: the units between two readings of one Meter.</summary>
public sealed record ChargeSegment(
    Guid MeterId,
    Guid FromReadingId,
    Guid ToReadingId,
    long FromValue,
    long ToValue
)
{
    public long Units => ToValue - FromValue;
}

/// <summary>How a charge was reached, kept with it when it is finalized.</summary>
public sealed record ChargeBreakdown(
    int ChargeableDays,
    int DaysInMonth,
    int OccupantDays,
    IReadOnlyList<ChargeSegment> Segments,
    long? Quantity,
    string Explanation
);

public sealed record ChargeLine(
    Guid ContractId,
    Guid ServiceId,
    Guid SeriesId,
    Guid VersionId,
    CalculationMethod Method,
    long Quantity,
    long? UnitPrice,
    long? FixedAmount,
    long Amount,
    ChargeBreakdown Breakdown
);

public static class ChargeBlockers
{
    public const string NoVersion = "no_version";
    public const string NoMeter = "no_meter";
    public const string MissingReading = "missing_reading";
}

public sealed record ChargeBlocker(Guid ContractId, Guid RoomId, Guid ServiceId, string Code);

public sealed record ChargeResult(
    IReadOnlyList<ChargeLine> Lines,
    IReadOnlyList<ChargeBlocker> Blockers
);

/// <summary>
/// Computes the arrears charges of one Contract in one period. Pure: the preview, the Contract
/// finalization and the period finalization all call it, so the screen and the stored result
/// never differ.
/// </summary>
public static class ChargeCalculator
{
    public static ChargeResult Calculate(
        BillingPeriod period,
        ChargeContract contract,
        IReadOnlyList<ChargePolicy> policies,
        IReadOnlyList<Meter> meters,
        IReadOnlyList<MeterReading> readings,
        IReadOnlyDictionary<Guid, long> usages,
        IReadOnlyDictionary<Guid, BillingPeriod> periods
    )
    {
        var lines = new List<ChargeLine>();
        var blockers = new List<ChargeBlocker>();
        var readingsByMeter = readings.ToLookup(reading => reading.MeterId);
        var window = ChargeableWindow(period, contract);
        var daysInMonth = DateTime.DaysInMonth(period.StartDate.Year, period.StartDate.Month);
        foreach (var policy in policies.Where(policy => !policy.NotApplicable))
        {
            if (policy.Version is not { } version || policy.SeriesId is not { } seriesId)
            {
                blockers.Add(
                    new(
                        contract.ContractId,
                        contract.RoomId,
                        policy.ServiceId,
                        ChargeBlockers.NoVersion
                    )
                );
                continue;
            }
            if (version.Method == CalculationMethod.NotApplicable || window is null)
            {
                continue;
            }
            var (start, end) = window.Value;
            var days = end.DayNumber - start.DayNumber;
            switch (version.Method)
            {
                case CalculationMethod.FixedPerRoom:
                    lines.Add(
                        Line(
                            contract,
                            policy,
                            seriesId,
                            version,
                            1,
                            Prorate(version.FixedAmount!.Value, days, daysInMonth),
                            new(days, daysInMonth, 0, [], null, $"{days}/{daysInMonth} days")
                        )
                    );
                    break;
                case CalculationMethod.FixedPerPerson:
                    var occupantDays = contract.Stays.Sum(stay =>
                        Overlap(stay.Start, stay.End, start, end)
                    );
                    lines.Add(
                        Line(
                            contract,
                            policy,
                            seriesId,
                            version,
                            occupantDays,
                            Prorate(version.FixedAmount!.Value, occupantDays, daysInMonth),
                            new(
                                days,
                                daysInMonth,
                                occupantDays,
                                [],
                                null,
                                $"{occupantDays} occupant days / {daysInMonth}"
                            )
                        )
                    );
                    break;
                case CalculationMethod.Quantity:
                    var quantity = usages.GetValueOrDefault(policy.ServiceId);
                    lines.Add(
                        Line(
                            contract,
                            policy,
                            seriesId,
                            version,
                            quantity,
                            quantity * version.UnitPrice!.Value,
                            new(
                                days,
                                daysInMonth,
                                0,
                                [],
                                quantity,
                                $"{quantity} x {version.UnitPrice}"
                            )
                        )
                    );
                    break;
                case CalculationMethod.Included:
                    lines.Add(
                        Line(
                            contract,
                            policy,
                            seriesId,
                            version,
                            0,
                            0,
                            new(days, daysInMonth, 0, [], null, "Included in the rent")
                        )
                    );
                    break;
                case CalculationMethod.MeteredRoom:
                    var metered = Metered(
                        period,
                        contract,
                        policy,
                        meters,
                        readingsByMeter,
                        periods
                    );
                    if (metered.Blocker is { } code)
                    {
                        blockers.Add(
                            new(contract.ContractId, contract.RoomId, policy.ServiceId, code)
                        );
                        break;
                    }
                    var units = metered.Segments.Sum(segment => segment.Units);
                    lines.Add(
                        Line(
                            contract,
                            policy,
                            seriesId,
                            version,
                            units,
                            units * version.UnitPrice!.Value,
                            new(
                                days,
                                daysInMonth,
                                0,
                                metered.Segments,
                                null,
                                $"{units} x {version.UnitPrice}"
                            )
                        )
                    );
                    break;
            }
        }
        return new(lines, blockers);
    }

    /// <summary>
    /// The chargeable days in the period as <c>[start, end)</c>: from the later of the period
    /// start and the charge start, to the earlier of the day after the period and the actual end.
    /// Null when there is none.
    /// </summary>
    public static (DateOnly Start, DateOnly End)? ChargeableWindow(
        BillingPeriod period,
        ChargeContract contract
    )
    {
        if (contract.ChargeStart is not { } chargeStart)
        {
            return null;
        }
        var start = Max(period.StartDate, chargeStart);
        var end = EndInPeriod(period, contract);
        return end > start ? (start, end) : null;
    }

    /// <summary>The first day the Contract no longer counts in the period: the day after it, or the actual end when sooner.</summary>
    private static DateOnly EndInPeriod(BillingPeriod period, ChargeContract contract)
    {
        var end = period.EndDate.AddDays(1);
        return contract.ActualEndDate is { } actualEnd && actualEnd < end ? actualEnd : end;
    }

    /// <summary>
    /// Whether a Meter was installed by the end of the period: its opening reading, the initial
    /// one or the one a replacement put in, is dated no later than the period end. A
    /// Meter installed later is not part of the period at all.
    /// </summary>
    public static bool ServesPeriod(
        BillingPeriod period,
        Guid meterId,
        IEnumerable<MeterReading> readings
    ) =>
        readings.Any(reading =>
            reading.MeterId == meterId
            && reading.Status == ReadingStatus.Official
            && reading.Context is ReadingContext.Initial or ReadingContext.ReplacementIn
            && reading.ReadingDate <= period.EndDate
        );

    /// <summary>
    /// Whether the Contract still lives in the Room at the end of the period, so the period's
    /// periodic reading closes its consumption.
    /// </summary>
    public static bool PresentAtEnd(BillingPeriod period, ChargeContract contract) =>
        contract.MovedInOn is { } movedIn
        && movedIn <= period.EndDate
        && (contract.ActualEndDate is null || contract.ActualEndDate > period.EndDate);

    /// <summary>
    /// The position a reading stands for: a periodic reading for the start of the day after its
    /// period, any other reading for the start of its own day.
    /// </summary>
    public static DateOnly Position(
        MeterReading reading,
        IReadOnlyDictionary<Guid, BillingPeriod> periods
    ) =>
        reading.Context == ReadingContext.Periodic
        && reading.BillingPeriodId is { } periodId
        && periods.TryGetValue(periodId, out var owner)
            ? owner.EndDate.AddDays(1)
            : reading.ReadingDate;

    private static (IReadOnlyList<ChargeSegment> Segments, string? Blocker) Metered(
        BillingPeriod period,
        ChargeContract contract,
        ChargePolicy policy,
        IReadOnlyList<Meter> meters,
        ILookup<Guid, MeterReading> readings,
        IReadOnlyDictionary<Guid, BillingPeriod> periods
    )
    {
        var utility = policy.Category.ToUtility();
        var roomMeters = meters
            .Where(meter =>
                meter.RoomId == contract.RoomId
                && meter.Utility == utility
                && ServesPeriod(period, meter.Id, readings[meter.Id])
            )
            .ToList();
        if (contract.MovedInOn is not { } movedIn)
        {
            // Nobody lives there yet, so nothing was consumed by this Contract.
            return ([], roomMeters.Count == 0 ? ChargeBlockers.NoMeter : null);
        }
        if (roomMeters.Count == 0)
        {
            return ([], ChargeBlockers.NoMeter);
        }
        var stayStart = Max(period.StartDate, movedIn);
        var stayEnd = EndInPeriod(period, contract);
        if (
            PresentAtEnd(period, contract)
            && roomMeters.Any(meter =>
                meter.Status == MeterStatus.Active
                && !readings[meter.Id]
                    .Any(reading =>
                        reading.Context == ReadingContext.Periodic
                        && reading.BillingPeriodId == period.Id
                        && reading.Status == ReadingStatus.Official
                    )
            )
        )
        {
            return ([], ChargeBlockers.MissingReading);
        }
        var segments = new List<ChargeSegment>();
        foreach (var meter in roomMeters)
        {
            var ordered = readings[meter.Id]
                .Where(reading => reading.Status == ReadingStatus.Official)
                .Select(reading => (Reading: reading, At: Position(reading, periods)))
                .OrderBy(point => point.At)
                // On one day a move-out closes the index before a move-in opens it.
                .ThenBy(point => point.Reading.Context == ReadingContext.MoveIn ? 1 : 0)
                .ThenBy(point => point.Reading.Value)
                .ToList();
            // The opening reading is the last one at or before the stay starts; the Meter's
            // initial reading opens it when the Meter came later.
            var opening = ordered.LastOrDefault(point => point.At <= stayStart);
            var points = ordered
                .Where(point => point.At > stayStart && point.At <= stayEnd)
                .ToList();
            if (opening.Reading is not null)
            {
                points.Insert(0, opening);
            }
            for (var index = 1; index < points.Count; index++)
            {
                var from = points[index - 1].Reading;
                var to = points[index].Reading;
                // A move-out and a move-in of the same day close and open the same index.
                if (
                    from.Context == ReadingContext.MoveOut
                    && from.ContractId != contract.ContractId
                )
                {
                    continue;
                }
                segments.Add(new(meter.Id, from.Id, to.Id, from.Value, to.Value));
            }
        }
        return (segments, null);
    }

    private static ChargeLine Line(
        ChargeContract contract,
        ChargePolicy policy,
        Guid seriesId,
        ServicePolicyVersion version,
        long quantity,
        long amount,
        ChargeBreakdown breakdown
    ) =>
        new(
            contract.ContractId,
            policy.ServiceId,
            seriesId,
            version.Id,
            version.Method,
            quantity,
            version.UnitPrice,
            version.FixedAmount,
            amount,
            breakdown
        );

    /// <summary>An amount per month for part of it, to the nearest VND, half away from zero.</summary>
    public static long Prorate(long monthly, long days, int daysInMonth) =>
        (long)decimal.Round(monthly * (decimal)days / daysInMonth, MidpointRounding.AwayFromZero);

    private static int Overlap(
        DateOnly start,
        DateOnly? end,
        DateOnly windowStart,
        DateOnly windowEnd
    )
    {
        var from = Max(start, windowStart);
        var to = end is { } stop && stop < windowEnd ? stop : windowEnd;
        return Math.Max(0, to.DayNumber - from.DayNumber);
    }

    private static DateOnly Max(DateOnly left, DateOnly right) => left > right ? left : right;
}
