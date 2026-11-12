using System.Globalization;
using BHMS_Backend.Domain.Properties;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Domain.UnitTests.Properties;

public sealed class RoomTests
{
    [TestCase(RoomStatus.Available)]
    [TestCase(RoomStatus.Inactive)]
    public void CreationShouldNormalizeIdentityAndPreserveCommercialData(RoomStatus status)
    {
        var room = Create(
            status: status,
            area: Room.MaximumArea,
            amount: long.MaxValue,
            capacity: int.MaxValue
        );
        room.Id.Version.ShouldBe(7);
        room.Code.Value.ShouldBe("p-101");
        room.NormalizedCode.ShouldBe("P-101");
        room.TypeLabel.ShouldBe("Studio");
        room.Status.ShouldBe(status);
        room.Area.ShouldBe(Room.MaximumArea);
        room.CurrentRentalPrice.Amount.ShouldBe(long.MaxValue);
        room.Capacity.ShouldBe(int.MaxValue);
        Create().Area.ShouldBeNull();
        Create(amount: 0).CurrentRentalPrice.ShouldBe(Money.Create(0));
    }

    [TestCase(-1L, "VND")]
    [TestCase(0L, "USD")]
    [TestCase(1L, "vnd")]
    public void MoneyShouldRejectNegativeAmountsAndUnsupportedCurrencies(
        long amount,
        string currency
    )
    {
        Should.Throw<ArgumentException>(() => Money.Create(amount, currency));
    }

    [TestCase("0")]
    [TestCase("-0.01")]
    [TestCase("0.001")]
    [TestCase("100000000")]
    public void AreaShouldRejectNonpositiveExcessPrecisionAndOverflow(string value)
    {
        var area = decimal.Parse(value, CultureInfo.InvariantCulture);
        Should.Throw<ArgumentException>(() => Create(area: area));
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void CapacityShouldBeAtLeastOne(int capacity)
    {
        Should.Throw<ArgumentOutOfRangeException>(() => Create(capacity: capacity));
    }

    [TestCase(RoomStatus.PendingMoveIn)]
    [TestCase(RoomStatus.Occupied)]
    [TestCase((RoomStatus)100)]
    public void CreationShouldRejectNoninitialStates(RoomStatus status)
    {
        Should.Throw<ArgumentException>(() => Create(status: status));
    }

    [TestCase("")]
    [TestCase(" ")]
    [TestCase("bad\nvalue")]
    public void RequiredTextShouldRejectEmptyAndControlCharacters(string value)
    {
        Should.Throw<ArgumentException>(() => Create(code: value));
        Should.Throw<ArgumentException>(() => Create(typeLabel: value));
    }

    [Test]
    public void FieldLimitsAndParentShapeShouldBeEnforced()
    {
        Should.Throw<ArgumentException>(() => Create(code: new string('C', 33)));
        Should.Throw<ArgumentException>(() => Create(typeLabel: new string('T', 101)));
        Create(code: new string('C', 32), typeLabel: new string('T', 100));
        Should.Throw<ArgumentException>(() =>
            Room.Create(
                Guid.Empty,
                null,
                null,
                "R",
                "T",
                null,
                Money.Create(0),
                1,
                RoomStatus.Available
            )
        );
        Should.Throw<ArgumentException>(() =>
            Room.Create(
                Guid.NewGuid(),
                null,
                Guid.NewGuid(),
                "R",
                "T",
                null,
                Money.Create(0),
                1,
                RoomStatus.Available
            )
        );
        Should.Throw<ArgumentException>(() =>
            Room.Create(
                Guid.NewGuid(),
                Guid.Empty,
                null,
                "R",
                "T",
                null,
                Money.Create(0),
                1,
                RoomStatus.Available
            )
        );
    }

    [Test]
    public void LifecycleShouldPermitOnlyAvailableInactiveTransitions()
    {
        var room = Create();
        room.Reactivate().ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
        room.Deactivate().ShouldBe(LifecycleTransitionOutcome.Succeeded);
        room.Status.ShouldBe(RoomStatus.Inactive);
        room.Deactivate().ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
        room.Reactivate().ShouldBe(LifecycleTransitionOutcome.Succeeded);
        room.Status.ShouldBe(RoomStatus.Available);
        foreach (var status in new[] { RoomStatus.PendingMoveIn, RoomStatus.Occupied })
        {
            // Represents a state hydrated after a future downstream-owned transition.
            typeof(Room).GetProperty(nameof(Room.Status))!.SetValue(room, status);
            room.Deactivate().ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
            room.Reactivate().ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
            room.Status.ShouldBe(status);
        }
    }

    [TestCase(false, false)]
    [TestCase(true, true)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    public void LocationPairShouldBeEnforcedOnCreationAndUpdate(bool hasBuilding, bool hasFloor)
    {
        Guid? buildingId = hasBuilding ? Guid.NewGuid() : null;
        Guid? floorId = hasFloor ? Guid.NewGuid() : null;
        Room MakeRoom() =>
            Room.Create(
                Guid.NewGuid(),
                buildingId,
                floorId,
                "R",
                "Studio",
                null,
                Money.Create(0),
                1,
                RoomStatus.Available
            );
        var room = Create();
        if (hasBuilding == hasFloor)
        {
            MakeRoom().BuildingId.ShouldBe(buildingId);
            room.UpdateDetails("Updated", 20, Money.Create(200), 3, buildingId, floorId);
            room.BuildingId.ShouldBe(buildingId);
            room.FloorId.ShouldBe(floorId);
            return;
        }
        Should.Throw<ArgumentException>(() => MakeRoom());
        var before = (
            room.Id,
            room.PropertyId,
            room.Code,
            room.TypeLabel,
            room.Area,
            room.CurrentRentalPrice,
            room.Capacity,
            room.BuildingId,
            room.FloorId,
            room.Status,
            room.Version
        );
        Should.Throw<ArgumentException>(() =>
            room.UpdateDetails("Changed", 20, Money.Create(200), 3, buildingId, floorId)
        );
        (
            room.Id,
            room.PropertyId,
            room.Code,
            room.TypeLabel,
            room.Area,
            room.CurrentRentalPrice,
            room.Capacity,
            room.BuildingId,
            room.FloorId,
            room.Status,
            room.Version
        ).ShouldBe(before);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void PairedLocationShouldStillRejectEitherEmptyId(bool emptyBuilding)
    {
        var buildingId = emptyBuilding ? Guid.Empty : Guid.NewGuid();
        var floorId = emptyBuilding ? Guid.NewGuid() : Guid.Empty;
        Room.IsValidLocation(buildingId, floorId).ShouldBeFalse();
        Should.Throw<ArgumentException>(() =>
            Room.Create(
                Guid.NewGuid(),
                buildingId,
                floorId,
                "R",
                "Studio",
                null,
                Money.Create(0),
                1,
                RoomStatus.Available
            )
        );
        var room = Create();
        Should.Throw<ArgumentException>(() =>
            room.UpdateDetails("Changed", null, Money.Create(0), 1, buildingId, floorId)
        );
        room.TypeLabel.ShouldBe("Studio");
        room.BuildingId.ShouldBeNull();
        room.FloorId.ShouldBeNull();
    }

    [Test]
    public void InvalidUpdateShouldLeaveEveryFieldAndIdentityUnchanged()
    {
        var room = Create();
        var id = room.Id;
        var property = room.PropertyId;
        Should.Throw<ArgumentException>(() =>
            room.UpdateDetails(
                "Changed",
                0.001m,
                Money.Create(200),
                3,
                Guid.NewGuid(),
                Guid.NewGuid()
            )
        );
        room.TypeLabel.ShouldBe("Studio");
        room.Area.ShouldBeNull();
        room.Capacity.ShouldBe(2);
        room.BuildingId.ShouldBeNull();
        room.CurrentRentalPrice.Amount.ShouldBe(1_000_000);
        room.UpdateDetails(" Updated ", 20, Money.Create(200), 3, null, null);
        room.Id.ShouldBe(id);
        room.PropertyId.ShouldBe(property);
        room.Code.Value.ShouldBe("p-101");
        room.TypeLabel.ShouldBe("Updated");
    }

    private static Room Create(
        string code = " p-101 ",
        string typeLabel = " Studio ",
        decimal? area = null,
        long amount = 1_000_000,
        int capacity = 2,
        RoomStatus status = RoomStatus.Available
    ) =>
        Room.Create(
            Guid.NewGuid(),
            null,
            null,
            code,
            typeLabel,
            area,
            Money.Create(amount),
            capacity,
            status
        );
}
