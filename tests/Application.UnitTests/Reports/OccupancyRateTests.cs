using BHMS_Backend.Application.Reports.Common;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Reports;

public sealed class OccupancyRateTests
{
    [TestCase(1, 4, 25)]
    [TestCase(0, 4, 0)]
    [TestCase(4, 4, 100)]
    [TestCase(1, 3, 33.33)]
    [TestCase(2, 3, 66.67)]
    public void The_rate_is_occupied_over_rentable_as_a_percentage(
        int occupied,
        int rentable,
        double expected
    ) => OccupancyRate.Of(occupied, rentable).ShouldBe((decimal)expected);

    [Test]
    public void No_rentable_room_gives_zero()
    {
        OccupancyRate.Of(0, 0).ShouldBe(0);
        OccupancyRate.Of(3, 0).ShouldBe(0);
    }
}
