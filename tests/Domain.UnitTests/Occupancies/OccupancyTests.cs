using BHMS_Backend.Domain.Occupancies;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Domain.UnitTests.Occupancies;

public sealed class OccupancyTests
{
    private static readonly DateOnly s_d = new(2026, 12, 10);

    [Test]
    public void LeavingAndEnteringOnTheSameDayShouldNotOverlap()
    {
        // AC-MG02-015: A leaves on D (end = D), B enters on D (start = D).
        Occupancy.Overlaps(s_d.AddDays(-30), s_d, s_d, null).ShouldBeFalse();
        Occupancy.Overlaps(s_d, null, s_d.AddDays(-30), s_d).ShouldBeFalse();
    }

    [Test]
    public void AStartBeforeTheOtherEndShouldOverlap()
    {
        Occupancy.Overlaps(s_d.AddDays(-30), s_d, s_d.AddDays(-1), null).ShouldBeTrue();
        Occupancy.Overlaps(s_d.AddDays(-1), null, s_d.AddDays(-30), s_d).ShouldBeTrue();
        Occupancy.Overlaps(s_d, s_d.AddDays(5), s_d.AddDays(2), s_d.AddDays(3)).ShouldBeTrue();
    }

    [Test]
    public void TwoOpenRangesShouldAlwaysOverlap() =>
        Occupancy.Overlaps(s_d, null, s_d.AddYears(2), null).ShouldBeTrue();

    [Test]
    public void AnEmptyRangeShouldOverlapNothing()
    {
        Occupancy.Overlaps(s_d, s_d, s_d.AddDays(-5), s_d.AddDays(5)).ShouldBeFalse();
        Occupancy.Overlaps(s_d.AddDays(-5), null, s_d, s_d).ShouldBeFalse();
        Occupancy.Overlaps(s_d, s_d, s_d, s_d).ShouldBeFalse();
    }

    [Test]
    public void DisjointRangesShouldNotOverlap() =>
        Occupancy.Overlaps(s_d, s_d.AddDays(5), s_d.AddDays(6), s_d.AddDays(9)).ShouldBeFalse();
}
