using BHMS_Backend.Application.Billing.Assignments;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Domain.Billing;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Occupancies;

namespace BHMS_Backend.Application.Billing.Charges;

/// <summary>One Contract of the period with what it uses for each arrears service.</summary>
public sealed record ChargeSubject(
    ChargeContract Contract,
    string ContractCode,
    IReadOnlyList<ChargePolicy> Policies,
    IReadOnlyDictionary<Guid, long> Usages,
    IReadOnlyList<ContractUsageDto> UsageRecords
);

/// <summary>
/// Everything the calculator reads for one period of a Property, loaded once. The preview,
/// the finalizations and the reading sheet share it, so they agree on what is charged.
/// </summary>
public sealed class ChargeInputs
{
    private ChargeInputs(
        BillingPeriod period,
        IReadOnlyList<ChargeSubject> subjects,
        IReadOnlyList<Meter> meters,
        IReadOnlyList<MeterReading> readings,
        IReadOnlyDictionary<Guid, BillingPeriod> periods
    )
    {
        Period = period;
        Subjects = subjects;
        Meters = meters;
        Readings = readings;
        Periods = periods;
        _readingsByMeter = readings.ToLookup(reading => reading.MeterId);
    }

    private readonly ILookup<Guid, MeterReading> _readingsByMeter;

    public BillingPeriod Period { get; }
    public IReadOnlyList<ChargeSubject> Subjects { get; }
    public IReadOnlyList<Meter> Meters { get; }
    public IReadOnlyList<MeterReading> Readings { get; }
    public IReadOnlyDictionary<Guid, BillingPeriod> Periods { get; }

    public ChargeResult Calculate(ChargeSubject subject) =>
        ChargeCalculator.Calculate(
            Period,
            subject.Contract,
            subject.Policies,
            Meters,
            Readings,
            subject.Usages,
            Periods
        );

    /// <summary>
    /// The active Meters whose periodic reading the period needs: those of a Room where a
    /// Contract still there at the end uses <c>metered_room</c> for that utility.
    /// </summary>
    public HashSet<Guid> RequiredMeterIds() =>
        [
            .. Subjects
                .Where(subject => ChargeCalculator.PresentAtEnd(Period, subject.Contract))
                .SelectMany(subject =>
                    subject
                        .Policies.Where(policy =>
                            !policy.NotApplicable
                            && policy.Version?.Method == CalculationMethod.MeteredRoom
                        )
                        .SelectMany(policy =>
                            Meters.Where(meter =>
                                meter.Status == MeterStatus.Active
                                && meter.RoomId == subject.Contract.RoomId
                                && meter.Utility == policy.Category.ToUtility()
                                && ChargeCalculator.ServesPeriod(
                                    Period,
                                    meter.Id,
                                    _readingsByMeter[meter.Id]
                                )
                            )
                        )
                )
                .Select(meter => meter.Id),
        ];

    public static async Task<ChargeInputs> LoadAsync(
        IApplicationDbContext context,
        BillingPeriod period,
        CancellationToken cancellationToken
    )
    {
        var propertyId = period.PropertyId;
        var contracts = await context
            .Contracts.AsNoTracking()
            .Include(contract => contract.Occupancies)
            .Where(contract =>
                contract.PropertyId == propertyId
                && (
                    contract.Status == ContractStatus.Active
                    || contract.Status == ContractStatus.Ended
                )
                && contract.StartDate <= period.EndDate
                && (contract.ActualEndDate == null || contract.ActualEndDate > period.StartDate)
            )
            .OrderBy(contract => contract.CodeSequence)
            .ToListAsync(cancellationToken);
        var contractIds = contracts.Select(contract => contract.Id).ToArray();
        var services = await context
            .Services.AsNoTracking()
            .Where(service => service.PropertyId == propertyId)
            .ToListAsync(cancellationToken);
        var series = await context
            .PolicySeries.AsNoTracking()
            .Where(candidate => candidate.PropertyId == propertyId)
            .ToListAsync(cancellationToken);
        var versions = await context
            .PolicyVersions.AsNoTracking()
            .Where(candidate =>
                candidate.PropertyId == propertyId && candidate.Status == PolicyVersionStatus.Active
            )
            .ToListAsync(cancellationToken);
        var assignments = await context
            .ContractServiceAssignments.AsNoTracking()
            .Where(assignment => contractIds.Contains(assignment.ContractId))
            .ToListAsync(cancellationToken);
        var usages = await context
            .ServiceUsages.AsNoTracking()
            .Where(usage =>
                usage.BillingPeriodId == period.Id && usage.Status == ReadingStatus.Official
            )
            .ToListAsync(cancellationToken);
        var roomIds = contracts.Select(contract => contract.RoomId).Distinct().ToArray();
        var meters = await context
            .Meters.AsNoTracking()
            .Where(meter => meter.PropertyId == propertyId && roomIds.Contains(meter.RoomId))
            .ToListAsync(cancellationToken);
        var meterIds = meters.Select(meter => meter.Id).ToArray();
        var readings = await context
            .MeterReadings.AsNoTracking()
            .Where(reading =>
                meterIds.Contains(reading.MeterId)
                && reading.Status == ReadingStatus.Official
                && reading.ReadingDate <= period.ReadingWindowEnd
            )
            .ToListAsync(cancellationToken);
        var periods = await context
            .BillingPeriods.AsNoTracking()
            .Where(candidate => candidate.PropertyId == propertyId)
            .ToDictionaryAsync(candidate => candidate.Id, cancellationToken);

        var month = new DateOnly(period.StartDate.Year, period.StartDate.Month, 1);
        var subjects = contracts
            .Select(contract =>
            {
                var own = assignments
                    .Where(assignment => assignment.ContractId == contract.Id)
                    .ToList();
                var ownUsages = usages.Where(usage => usage.ContractId == contract.Id).ToList();
                var policies = services
                    .Select(service =>
                    {
                        var (assignment, chosen, version) = PolicyResolver.Pick(
                            service,
                            series,
                            versions,
                            own,
                            month
                        );
                        return (service, assignment, chosen, version);
                    })
                    // Prepaid amounts are billed with the rent, not here.
                    .Where(pick => pick.chosen?.Timing != ChargeTiming.Prepaid)
                    .Select(pick => new ChargePolicy(
                        pick.service.Id,
                        pick.service.Category,
                        pick.chosen?.Id,
                        pick.version,
                        pick.assignment?.Choice == AssignmentChoice.NotApplicable
                    ))
                    .ToList();
                return new ChargeSubject(
                    ToChargeContract(contract),
                    contract.Code,
                    policies,
                    ownUsages.ToDictionary(usage => usage.ServiceId, usage => usage.Quantity),
                    ownUsages
                        .Select(usage => new ContractUsageDto(
                            usage.Id,
                            usage.ServiceId,
                            usage.Quantity
                        ))
                        .ToList()
                );
            })
            .ToList();
        return new ChargeInputs(period, subjects, meters, readings, periods);
    }

    internal static ChargeContract ToChargeContract(Contract contract)
    {
        var stays = contract
            .Occupancies.Where(stay =>
                stay.Status is OccupancyStatus.Active or OccupancyStatus.Ended
            )
            .Select(stay => new ChargeStay(stay.StartDate, stay.EndDate))
            .ToList();
        var movedIn = stays.Count == 0 ? (DateOnly?)null : stays.Min(stay => stay.Start);
        var chargeStart =
            contract.Terms.ChargeStartBasis == ChargeStartBasis.ActualMoveIn
                ? movedIn
                : contract.StartDate;
        return new ChargeContract(
            contract.Id,
            contract.RoomId,
            chargeStart,
            contract.ActualEndDate,
            stays
        );
    }
}
