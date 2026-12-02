using BHMS_Backend.Domain.Billing;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Domain.UnitTests.Billing;

public sealed class BillingPeriodTests
{
    private static readonly DateOnly s_today = new(2026, 12, 3);
    private static readonly Guid s_property = Guid.NewGuid();

    [Test]
    public void TheFirstPeriodMayStartMidMonthAndRunsToTheMonthEnd()
    {
        var period = BillingPeriod.OpenFirst(s_property, new DateOnly(2026, 11, 16), s_today);

        period.Code.ShouldBe("2026-11");
        period.StartDate.ShouldBe(new DateOnly(2026, 11, 16));
        period.EndDate.ShouldBe(new DateOnly(2026, 11, 30));
        period.Status.ShouldBe(BillingPeriodStatus.Open);
        period.ReadingWindowStart.ShouldBe(new DateOnly(2026, 11, 25));
        period.ReadingWindowEnd.ShouldBe(new DateOnly(2026, 12, 5));
        Should.Throw<ArgumentException>(() =>
            BillingPeriod.OpenFirst(s_property, s_today.AddDays(1), s_today)
        );
    }

    [Test]
    public void TheNextPeriodIsTheNextMonthOnceItsFirstDayHasArrived()
    {
        var november = BillingPeriod.OpenFirst(s_property, new DateOnly(2026, 11, 16), s_today);

        var december = november.OpenNext(s_today);

        december.Code.ShouldBe("2026-12");
        december.StartDate.ShouldBe(new DateOnly(2026, 12, 1));
        december.EndDate.ShouldBe(new DateOnly(2026, 12, 31));
        Should.Throw<InvalidOperationException>(() => december.OpenNext(s_today));
    }

    [Test]
    public void AStayOverlapsThePeriodWhenAnyOfItsDaysFallsInside()
    {
        var period = BillingPeriod.OpenFirst(s_property, new DateOnly(2026, 11, 1), s_today);

        period.Overlaps(new DateOnly(2026, 10, 1), null).ShouldBeTrue();
        period.Overlaps(new DateOnly(2026, 11, 30), null).ShouldBeTrue();
        period.Overlaps(new DateOnly(2026, 12, 1), null).ShouldBeFalse();
        // The end is the first day no longer there.
        period.Overlaps(new DateOnly(2026, 10, 1), new DateOnly(2026, 11, 1)).ShouldBeFalse();
        period.Overlaps(new DateOnly(2026, 10, 1), new DateOnly(2026, 11, 2)).ShouldBeTrue();
    }

    [Test]
    public void APeriodicReadingStaysInsideItsWindow()
    {
        var period = BillingPeriod.OpenFirst(s_property, new DateOnly(2026, 11, 1), s_today);
        var meter = Guid.NewGuid();

        var reading = MeterReading.RecordPeriodic(
            meter,
            period,
            new DateOnly(2026, 12, 2),
            145,
            null,
            null,
            s_today
        );

        reading.Context.ShouldBe(ReadingContext.Periodic);
        reading.BillingPeriodId.ShouldBe(period.Id);
        Should.Throw<ArgumentException>(() =>
            MeterReading.RecordPeriodic(
                meter,
                period,
                new DateOnly(2026, 11, 24),
                145,
                null,
                null,
                s_today
            )
        );
    }

    [Test]
    public void ACorrectionSupersedesTheReadingAndStaysBetweenItsNeighbours()
    {
        var period = BillingPeriod.OpenFirst(s_property, new DateOnly(2026, 11, 1), s_today);
        var meter = Guid.NewGuid();
        var reading = MeterReading.RecordPeriodic(
            meter,
            period,
            new DateOnly(2026, 11, 30),
            145,
            null,
            null,
            s_today
        );

        var correction = reading.Correct(
            new DateOnly(2026, 11, 30),
            140,
            " Đọc nhầm ",
            null,
            null,
            s_today
        );

        reading.Status.ShouldBe(ReadingStatus.Superseded);
        reading.SupersededById.ShouldBe(correction.Id);
        correction.Status.ShouldBe(ReadingStatus.Official);
        correction.Reason.ShouldBe("Đọc nhầm");
        correction.BillingPeriodId.ShouldBe(period.Id);
        Should.Throw<InvalidOperationException>(() =>
            reading.Correct(new DateOnly(2026, 11, 30), 141, "Again", null, null, s_today)
        );
        Should.Throw<ArgumentException>(() =>
            correction.Correct(new DateOnly(2026, 11, 30), 141, " ", null, null, s_today)
        );
    }

    [Test]
    public void AHandoverReadingNamesItsContractAndContext()
    {
        var contract = Guid.NewGuid();
        var meter = Guid.NewGuid();

        var moveIn = MeterReading.RecordHandover(
            meter,
            contract,
            moveIn: true,
            s_today,
            120,
            null,
            null,
            s_today
        );
        var moveOut = MeterReading.RecordHandover(
            meter,
            contract,
            moveIn: false,
            s_today,
            120,
            moveIn,
            null,
            s_today
        );

        moveIn.Context.ShouldBe(ReadingContext.MoveIn);
        moveIn.ContractId.ShouldBe(contract);
        moveIn.BillingPeriodId.ShouldBeNull();
        moveOut.Context.ShouldBe(ReadingContext.MoveOut);
        Should.Throw<ArgumentException>(() =>
            MeterReading.RecordHandover(
                meter,
                Guid.Empty,
                moveIn: true,
                s_today,
                120,
                null,
                null,
                s_today
            )
        );
        Should.Throw<ArgumentException>(() =>
            MeterReading.RecordHandover(meter, contract, false, s_today, 119, moveIn, null, s_today)
        );
    }
}
