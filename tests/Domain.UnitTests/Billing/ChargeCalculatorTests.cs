using BHMS_Backend.Domain.Billing;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Domain.UnitTests.Billing;

public sealed class ChargeCalculatorTests
{
    private static readonly DateOnly s_today = new(2027, 1, 31);
    private static readonly Guid s_property = Guid.NewGuid();
    private static readonly Guid s_room = Guid.NewGuid();

    private static readonly BillingPeriod s_november = BillingPeriod.OpenFirst(
        s_property,
        new DateOnly(2026, 11, 1),
        s_today
    );
    private static readonly BillingPeriod s_december = s_november.OpenNext(s_today);

    private static readonly Dictionary<Guid, BillingPeriod> s_periods = new()
    {
        [s_november.Id] = s_november,
        [s_december.Id] = s_december,
    };

    private static (ServiceDefinition Service, ServicePolicySeries Series) Service(
        ServiceCategory category
    ) =>
        ServiceDefinition.Create(
            s_property,
            $"S{category}",
            "Dịch vụ",
            category,
            "Giá",
            ChargeTiming.Arrears
        );

    private static ChargePolicy Policy(
        ServiceCategory category,
        CalculationMethod method,
        long? unitPrice = null,
        long? fixedAmount = null
    )
    {
        var (service, series) = Service(category);
        var version = ServicePolicyVersion.Create(
            series,
            category,
            new DateOnly(2026, 11, 1),
            method,
            unitPrice,
            fixedAmount,
            null
        );
        version.Publish();
        return new ChargePolicy(service.Id, category, series.Id, version, false);
    }

    private static ChargeContract Contract(
        DateOnly start,
        DateOnly? end = null,
        params ChargeStay[] stays
    ) => new(Guid.NewGuid(), s_room, start, end, stays.Length == 0 ? [new(start, end)] : stays);

    private static ChargeResult Calculate(
        BillingPeriod period,
        ChargeContract contract,
        ChargePolicy policy,
        IReadOnlyList<Meter>? meters = null,
        IReadOnlyList<MeterReading>? readings = null,
        long quantity = 0
    ) =>
        ChargeCalculator.Calculate(
            period,
            contract,
            [policy],
            meters ?? [],
            readings ?? [],
            new Dictionary<Guid, long> { [policy.ServiceId] = quantity },
            s_periods
        );

    [Test]
    public void AC_MG04_007_AChangeOfContractShouldSplitTheConsumptionAndLeaveTheVacancyOut()
    {
        var policy = Policy(
            ServiceCategory.Electricity,
            CalculationMethod.MeteredRoom,
            unitPrice: 3500
        );
        var (meter, initial) = Meter.Create(
            s_property,
            s_room,
            "E-1",
            null,
            null,
            UtilityType.Electricity,
            new DateOnly(2026, 10, 31),
            50,
            s_today
        );
        var november = MeterReading.RecordPeriodic(
            meter.Id,
            s_november,
            new DateOnly(2026, 11, 30),
            100,
            initial,
            null,
            s_today
        );
        var a = Contract(new DateOnly(2026, 11, 1), new DateOnly(2026, 12, 10));
        var b = Contract(new DateOnly(2026, 12, 15));
        var moveOut = MeterReading.RecordHandover(
            meter.Id,
            a.ContractId,
            false,
            new DateOnly(2026, 12, 10),
            130,
            november,
            null,
            s_today
        );
        var moveIn = MeterReading.RecordHandover(
            meter.Id,
            b.ContractId,
            true,
            new DateOnly(2026, 12, 15),
            138,
            moveOut,
            null,
            s_today
        );
        var december = MeterReading.RecordPeriodic(
            meter.Id,
            s_december,
            new DateOnly(2026, 12, 31),
            170,
            moveIn,
            null,
            s_today
        );
        MeterReading[] readings = [initial, november, moveOut, moveIn, december];

        var aLine = Calculate(s_december, a, policy, [meter], readings)
            .Lines.ShouldHaveSingleItem();
        var bLine = Calculate(s_december, b, policy, [meter], readings)
            .Lines.ShouldHaveSingleItem();

        aLine.Quantity.ShouldBe(30);
        aLine.Amount.ShouldBe(30 * 3500);
        bLine.Quantity.ShouldBe(32);
        bLine.Amount.ShouldBe(32 * 3500);
    }

    [Test]
    public void AMoveOutAndAMoveInOnTheSameDayShouldShareTheIndex()
    {
        var policy = Policy(
            ServiceCategory.Water,
            CalculationMethod.MeteredRoom,
            unitPrice: 15_000
        );
        var (meter, initial) = Meter.Create(
            s_property,
            s_room,
            "W-1",
            null,
            null,
            UtilityType.Water,
            new DateOnly(2026, 10, 31),
            10,
            s_today
        );
        var november = MeterReading.RecordPeriodic(
            meter.Id,
            s_november,
            new DateOnly(2026, 12, 2),
            20,
            initial,
            null,
            s_today
        );
        var a = Contract(new DateOnly(2026, 11, 1), new DateOnly(2026, 12, 12));
        var b = Contract(new DateOnly(2026, 12, 12));
        var moveOut = MeterReading.RecordHandover(
            meter.Id,
            a.ContractId,
            false,
            new DateOnly(2026, 12, 12),
            25,
            november,
            null,
            s_today
        );
        var moveIn = MeterReading.RecordHandover(
            meter.Id,
            b.ContractId,
            true,
            new DateOnly(2026, 12, 12),
            25,
            moveOut,
            null,
            s_today
        );
        var december = MeterReading.RecordPeriodic(
            meter.Id,
            s_december,
            new DateOnly(2026, 12, 29),
            31,
            moveIn,
            null,
            s_today
        );
        MeterReading[] readings = [initial, november, moveOut, moveIn, december];

        // The November reading dated 2 December still stands for the end of November.
        Calculate(s_december, a, policy, [meter], readings).Lines.Single().Quantity.ShouldBe(5);
        Calculate(s_december, b, policy, [meter], readings).Lines.Single().Quantity.ShouldBe(6);
    }

    [Test]
    public void AReplacementShouldAddTheUnitsOfBothMeters()
    {
        var policy = Policy(
            ServiceCategory.Electricity,
            CalculationMethod.MeteredRoom,
            unitPrice: 3000
        );
        var (meter, initial) = Meter.Create(
            s_property,
            s_room,
            "E-1",
            null,
            null,
            UtilityType.Electricity,
            new DateOnly(2026, 10, 31),
            0,
            s_today
        );
        var november = MeterReading.RecordPeriodic(
            meter.Id,
            s_november,
            new DateOnly(2026, 11, 30),
            100,
            initial,
            null,
            s_today
        );
        var (replacement, final, first) = meter.Replace(
            "E-2",
            null,
            null,
            new DateOnly(2026, 12, 20),
            160,
            0,
            november,
            s_today
        );
        var december = MeterReading.RecordPeriodic(
            replacement.Id,
            s_december,
            new DateOnly(2026, 12, 31),
            25,
            first,
            null,
            s_today
        );
        var contract = Contract(new DateOnly(2026, 11, 1));

        var line = Calculate(
            s_december,
            contract,
            policy,
            [meter, replacement],
            [initial, november, final, first, december]
        )
            .Lines.Single();

        line.Quantity.ShouldBe(85);
        line.Breakdown.Segments.Count.ShouldBe(2);
    }

    [Test]
    public void AMissingPeriodicReadingOrMeterShouldBlockTheCharge()
    {
        var policy = Policy(
            ServiceCategory.Electricity,
            CalculationMethod.MeteredRoom,
            unitPrice: 3500
        );
        var contract = Contract(new DateOnly(2026, 11, 1));

        Calculate(s_december, contract, policy)
            .Blockers.Single()
            .Code.ShouldBe(ChargeBlockers.NoMeter);
        var (meter, initial) = Meter.Create(
            s_property,
            s_room,
            "E-1",
            null,
            null,
            UtilityType.Electricity,
            new DateOnly(2026, 10, 31),
            0,
            s_today
        );
        Calculate(s_december, contract, policy, [meter], [initial])
            .Blockers.Single()
            .Code.ShouldBe(ChargeBlockers.MissingReading);
    }

    [Test]
    public void AMeterInstalledAfterThePeriodEndShouldNotServeThatPeriod()
    {
        var policy = Policy(
            ServiceCategory.Electricity,
            CalculationMethod.MeteredRoom,
            unitPrice: 1000
        );
        // Installed on the first day of December, inside November's reading window.
        var (meter, initial) = Meter.Create(
            s_property,
            s_room,
            "E-1",
            null,
            null,
            UtilityType.Electricity,
            new DateOnly(2026, 12, 1),
            500,
            s_today
        );

        ChargeCalculator.ServesPeriod(s_november, meter.Id, [initial]).ShouldBeFalse();
        ChargeCalculator.ServesPeriod(s_december, meter.Id, [initial]).ShouldBeTrue();
        Calculate(s_november, Contract(new DateOnly(2026, 11, 1)), policy, [meter], [initial])
            .Blockers.Single()
            .Code.ShouldBe(ChargeBlockers.NoMeter);
    }

    [Test]
    public void AMeterInstalledDuringTheStayShouldCountFromItsInitialReading()
    {
        var policy = Policy(
            ServiceCategory.Electricity,
            CalculationMethod.MeteredRoom,
            unitPrice: 1000
        );
        var (meter, initial) = Meter.Create(
            s_property,
            s_room,
            "E-1",
            null,
            null,
            UtilityType.Electricity,
            new DateOnly(2026, 12, 10),
            500,
            s_today
        );
        var december = MeterReading.RecordPeriodic(
            meter.Id,
            s_december,
            new DateOnly(2026, 12, 31),
            540,
            initial,
            null,
            s_today
        );

        Calculate(
            s_december,
            Contract(new DateOnly(2026, 11, 1)),
            policy,
            [meter],
            [initial, december]
        )
            .Lines.Single()
            .Quantity.ShouldBe(40);
    }

    [Test]
    public void FixedAmountsShouldFollowTheChargeableDaysAndOccupantDays()
    {
        var perRoom = Policy(
            ServiceCategory.Other,
            CalculationMethod.FixedPerRoom,
            fixedAmount: 100_000
        );
        var perPerson = Policy(
            ServiceCategory.Other,
            CalculationMethod.FixedPerPerson,
            fixedAmount: 50_000
        );
        // AC-MG05-007: a move-in on 16 November charges 15 of 30 days.
        var movedIn = Contract(new DateOnly(2026, 11, 16));
        Calculate(s_november, movedIn, perRoom).Lines.Single().Amount.ShouldBe(50_000);
        Calculate(s_december, movedIn, perRoom).Lines.Single().Amount.ShouldBe(100_000);
        // AC-MG05-008: the end on 21 December charges 20 of 31 days.
        var leaving = Contract(new DateOnly(2026, 11, 1), new DateOnly(2026, 12, 21));
        Calculate(s_december, leaving, perRoom).Lines.Single().Amount.ShouldBe(64_516);

        var two = Contract(
            new DateOnly(2026, 11, 1),
            null,
            new ChargeStay(new DateOnly(2026, 11, 1), null),
            new ChargeStay(new DateOnly(2026, 12, 22), null)
        );
        var line = Calculate(s_december, two, perPerson).Lines.Single();
        line.Quantity.ShouldBe(41);
        line.Amount.ShouldBe(66_129);
    }

    [Test]
    public void QuantityIncludedAndNotApplicableShouldFollowTheirMethod()
    {
        var contract = Contract(new DateOnly(2026, 11, 1));

        Calculate(
            s_december,
            contract,
            Policy(ServiceCategory.Other, CalculationMethod.Quantity, unitPrice: 20_000),
            quantity: 3
        )
            .Lines.Single()
            .Amount.ShouldBe(60_000);
        Calculate(s_december, contract, Policy(ServiceCategory.Other, CalculationMethod.Included))
            .Lines.Single()
            .Amount.ShouldBe(0);
        Calculate(
            s_december,
            contract,
            Policy(ServiceCategory.Other, CalculationMethod.NotApplicable)
        )
            .Lines.ShouldBeEmpty();
        var (service, _) = Service(ServiceCategory.Other);
        Calculate(
            s_december,
            contract,
            new ChargePolicy(service.Id, ServiceCategory.Other, null, null, true)
        )
            .Lines.ShouldBeEmpty();
        Calculate(
            s_december,
            contract,
            new ChargePolicy(service.Id, ServiceCategory.Other, Guid.NewGuid(), null, false)
        )
            .Blockers.Single()
            .Code.ShouldBe(ChargeBlockers.NoVersion);
    }

    [Test]
    public void AContractOutsideThePeriodShouldHaveNoCharge()
    {
        var policy = Policy(
            ServiceCategory.Other,
            CalculationMethod.FixedPerRoom,
            fixedAmount: 100_000
        );

        Calculate(s_november, Contract(new DateOnly(2026, 12, 5)), policy).Lines.ShouldBeEmpty();
        Calculate(
            s_december,
            Contract(new DateOnly(2026, 11, 1), new DateOnly(2026, 12, 1)),
            policy
        )
            .Lines.ShouldBeEmpty();
    }
}
