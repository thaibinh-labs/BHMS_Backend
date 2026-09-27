using BHMS_Backend.Domain.Properties;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Domain.UnitTests.Properties;

public class RoomTests
{
    [Test]
    public void MoneyAcceptsNonNegativeVndAndRejectsOtherCurrency()
    {
        Money.Create(0).Amount.ShouldBe(0);
        Money.Create(long.MaxValue, "vnd").Currency.ShouldBe("VND");
        Should.Throw<ArgumentOutOfRangeException>(() => Money.Create(-1));
        Should.Throw<ArgumentException>(() => Money.Create(1, "USD"));
    }

    [Test]
    public void CreateSupportsDirectPropertyRoomAndOptionalArea()
    {
        var propertyId = Guid.CreateVersion7();
        var room = Room.Create(propertyId, " 101 ", " Studio ", null, 1_500_000, 2);
        room.PropertyId.ShouldBe(propertyId);
        room.BuildingId.ShouldBeNull();
        room.FloorId.ShouldBeNull();
        room.Code.NormalizedValue.ShouldBe("101");
        room.TypeLabel.ShouldBe("Studio");
        room.Area.ShouldBeNull();
        room.CurrentRent.Amount.ShouldBe(1_500_000);
        room.Capacity.ShouldBe(2);
        room.Status.ShouldBe(RoomStatus.Available);
        Room.Create(propertyId, "102", "Single", null, 0, 1, status: RoomStatus.Inactive)
            .Status.ShouldBe(RoomStatus.Inactive);
    }

    [Test]
    public void RoomValidatesHierarchyCommercialDataAndInitialStatus()
    {
        var propertyId = Guid.CreateVersion7();
        Should.Throw<ArgumentException>(() => Room.Create(propertyId, "1", "Studio", null, 1, 1,
            floorId: Guid.CreateVersion7()));
        Should.Throw<ArgumentOutOfRangeException>(() => Room.Create(propertyId, "1", "Studio", 0, 1, 1));
        Should.Throw<ArgumentOutOfRangeException>(() => Room.Create(propertyId, "1", "Studio", 1.234m, 1, 1));
        Should.Throw<ArgumentOutOfRangeException>(() => Room.Create(propertyId, "1", "Studio", null, 1, 0));
        Should.Throw<ArgumentException>(() => Room.Create(propertyId, "1", "Studio", null, 1, 1,
            status: RoomStatus.Occupied));
        Should.Throw<ArgumentException>(() => Room.Create(propertyId, "1", "", null, 1, 1));
        Should.Throw<ArgumentException>(() => Room.Create(propertyId, "1", new string('T', 101), null, 1, 1));
    }

    [Test]
    public void RoomLifecycleOnlyTransitionsAvailableAndInactive()
    {
        var room = Room.Create(Guid.CreateVersion7(), "101", "Studio", null, 0, 1);
        room.Deactivate().ShouldBeTrue();
        room.Deactivate().ShouldBeFalse();
        room.Reactivate().ShouldBeTrue();
        room.Reactivate().ShouldBeFalse();
        room.Status.ShouldBe(RoomStatus.Available);
    }
}
