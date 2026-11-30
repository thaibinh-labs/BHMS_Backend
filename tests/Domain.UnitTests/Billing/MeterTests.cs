using BHMS_Backend.Domain.Billing;
using BHMS_Backend.Domain.Properties;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Domain.UnitTests.Billing;

public sealed class MeterTests
{
    private static readonly DateOnly s_today = new(2026, 11, 30);
    private static readonly Guid s_property = Guid.NewGuid();

    private static (Meter Meter, MeterReading Initial) Create(
        MeterKind kind = MeterKind.Room,
        Guid[]? rooms = null,
        long value = 100,
        DateOnly? on = null
    ) =>
        Meter.Create(
            s_property,
            "  E-101 ",
            " sn-01 ",
            null,
            UtilityType.Electricity,
            kind,
            rooms ?? [Guid.NewGuid()],
            on ?? s_today.AddDays(-10),
            value,
            s_today
        );

    [Test]
    public void CreateShouldStartActiveWithAnOfficialInitialReadingAndActiveCoverage()
    {
        var room = Guid.NewGuid();

        var (meter, initial) = Create(rooms: [room]);

        meter.Status.ShouldBe(MeterStatus.Active);
        meter.Code.Value.ShouldBe("E-101");
        meter.NormalizedCode.ShouldBe("E-101");
        meter.Serial.ShouldBe("sn-01");
        meter.NormalizedSerial.ShouldBe("SN-01");
        meter.Utility.Unit().ShouldBe(MeterUnitValues.KilowattHour);
        meter.Rooms.ShouldHaveSingleItem().RoomId.ShouldBe(room);
        meter.Rooms.Single().IsActive.ShouldBeTrue();
        meter.Rooms.Single().Kind.ShouldBe(MeterKind.Room);
        initial.MeterId.ShouldBe(meter.Id);
        initial.Context.ShouldBe(ReadingContext.Initial);
        initial.Status.ShouldBe(ReadingStatus.Official);
        initial.Value.ShouldBe(100);
    }

    [Test]
    public void CoverageShouldMatchTheKind()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();

        Meter.IsValidCoverage(MeterKind.Room, [a]).ShouldBeTrue();
        Meter.IsValidCoverage(MeterKind.Room, [a, b]).ShouldBeFalse();
        Meter.IsValidCoverage(MeterKind.Room, []).ShouldBeFalse();
        Meter.IsValidCoverage(MeterKind.Master, [a, b]).ShouldBeTrue();
        Meter.IsValidCoverage(MeterKind.Master, [a]).ShouldBeFalse();
        Meter.IsValidCoverage(MeterKind.Master, [a, a]).ShouldBeFalse();
        Meter.IsValidCoverage(MeterKind.Master, [a, Guid.Empty]).ShouldBeFalse();
        Should.Throw<ArgumentException>(() => Create(MeterKind.Master, [a]));
    }

    [Test]
    public void AnInitialReadingShouldNotBeInTheFutureOrNegative()
    {
        Should.Throw<ArgumentException>(() => Create(on: s_today.AddDays(1)));
        Should.Throw<ArgumentException>(() => Create(value: -1));
        Create(on: s_today).Initial.ReadingDate.ShouldBe(s_today);
    }

    [Test]
    public void DeactivateAndReactivateShouldMoveTheCoverageFlag()
    {
        var (meter, _) = Create();

        meter.Deactivate().ShouldBe(LifecycleTransitionOutcome.Succeeded);
        meter.Status.ShouldBe(MeterStatus.Inactive);
        meter.Rooms.Single().IsActive.ShouldBeFalse();
        meter.Deactivate().ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);

        meter.Reactivate().ShouldBe(LifecycleTransitionOutcome.Succeeded);
        meter.Status.ShouldBe(MeterStatus.Active);
        meter.Rooms.Single().IsActive.ShouldBeTrue();
        meter.Reactivate().ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
    }

    [Test]
    public void ReplaceShouldCloseTheOldMeterAndStartANewOneOnTheSameRooms()
    {
        var rooms = new[] { Guid.NewGuid(), Guid.NewGuid() };
        var (meter, initial) = Create(MeterKind.Master, rooms);
        var on = s_today.AddDays(-1);

        var (replacement, final, first) = meter.Replace(
            "E-102",
            null,
            null,
            on,
            180,
            0,
            initial,
            s_today
        );

        meter.Status.ShouldBe(MeterStatus.Replaced);
        meter.Rooms.ShouldAllBe(room => !room.IsActive);
        final.MeterId.ShouldBe(meter.Id);
        final.Context.ShouldBe(ReadingContext.ReplacementOut);
        final.Value.ShouldBe(180);
        replacement.ReplacesMeterId.ShouldBe(meter.Id);
        replacement.Kind.ShouldBe(MeterKind.Master);
        replacement.Utility.ShouldBe(UtilityType.Electricity);
        replacement.Status.ShouldBe(MeterStatus.Active);
        replacement.Rooms.Select(room => room.RoomId).ShouldBe(rooms, ignoreOrder: true);
        replacement.Rooms.ShouldAllBe(room => room.IsActive);
        first.MeterId.ShouldBe(replacement.Id);
        first.Context.ShouldBe(ReadingContext.ReplacementIn);
        first.ReadingDate.ShouldBe(on);
        meter.Deactivate().ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
        meter.Reactivate().ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
    }

    [Test]
    public void ReplaceShouldRefuseAFinalReadingBelowOrBeforeTheLatestOne()
    {
        var (meter, initial) = Create(value: 100, on: s_today.AddDays(-5));

        Should.Throw<ArgumentException>(() =>
            meter.Replace("E-2", null, null, s_today, 99, 0, initial, s_today)
        );
        Should.Throw<ArgumentException>(() =>
            meter.Replace("E-2", null, null, s_today.AddDays(-6), 120, 0, initial, s_today)
        );
        meter.Status.ShouldBe(MeterStatus.Active);
    }

    [Test]
    public void OnlyAnActiveMeterShouldBeReplaced()
    {
        var (meter, initial) = Create();
        meter.Deactivate();

        Should.Throw<InvalidOperationException>(() =>
            meter.Replace("E-2", null, null, s_today, 120, 0, initial, s_today)
        );
    }

    [Test]
    public void NextReadingShouldAllowTheSameDayAndValueButNotLess()
    {
        var (_, initial) = Create(value: 100, on: s_today.AddDays(-1));

        MeterReading.IsValidNext(s_today.AddDays(-1), 100, initial, s_today).ShouldBeTrue();
        MeterReading.IsValidNext(s_today, 145, initial, s_today).ShouldBeTrue();
        MeterReading.IsValidNext(s_today, 99, initial, s_today).ShouldBeFalse();
        MeterReading.IsValidNext(s_today.AddDays(-2), 120, initial, s_today).ShouldBeFalse();
        MeterReading.IsValidNext(s_today.AddDays(1), 120, initial, s_today).ShouldBeFalse();
    }

    [Test]
    public void UpdateDetailsShouldTrimAndClearOptionalText()
    {
        var (meter, _) = Create();

        meter.UpdateDetails(" W-9 ", "  ", " gần cửa ");

        meter.Code.Value.ShouldBe("W-9");
        meter.Serial.ShouldBeNull();
        meter.NormalizedSerial.ShouldBeNull();
        meter.Note.ShouldBe("gần cửa");
    }

    [Test]
    public void CanonicalValuesShouldRoundTrip()
    {
        foreach (var value in MeterStatusValues.All)
        {
            MeterValueExtensions.ParseStatus(value).ToCanonicalValue().ShouldBe(value);
        }
        foreach (var value in UtilityTypeValues.All)
        {
            MeterValueExtensions.ParseUtility(value).ToCanonicalValue().ShouldBe(value);
        }
        foreach (var value in MeterKindValues.All)
        {
            MeterValueExtensions.ParseKind(value).ToCanonicalValue().ShouldBe(value);
        }
        foreach (var value in ReadingContextValues.All)
        {
            MeterValueExtensions.ParseContext(value).ToCanonicalValue().ShouldBe(value);
        }
        UtilityType.Water.Unit().ShouldBe(MeterUnitValues.CubicMetre);
        MeterValueExtensions.TryParseStatus("retired", out _).ShouldBeFalse();
    }
}
