using BHMS_Backend.Application.Properties.Rooms.Commands.CreateRoom;
using BHMS_Backend.Application.Properties.Rooms.Commands.UpdateRoom;
using BHMS_Backend.Application.Properties.Rooms.Queries.GetPropertyRooms;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Properties;

public sealed class RoomLocationValidationTests
{
    [TestCase(false, false)]
    [TestCase(true, true)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    public void CreateAndUpdateShouldUseIdenticalPairRulesAndFloorField(bool building, bool floor)
    {
        Guid? buildingId = building ? Guid.NewGuid() : null;
        Guid? floorId = floor ? Guid.NewGuid() : null;
        var create = new CreateRoomCommandValidator().Validate(
            new CreateRoomCommand(
                Guid.NewGuid(),
                buildingId,
                floorId,
                "R",
                "Studio",
                null,
                0,
                1,
                "available"
            )
        );
        var update = new UpdateRoomCommandValidator().Validate(
            new UpdateRoomCommand(
                Guid.NewGuid(),
                Guid.NewGuid(),
                "Studio",
                null,
                0,
                1,
                buildingId,
                floorId,
                1
            )
        );
        create.IsValid.ShouldBe(building == floor);
        update.IsValid.ShouldBe(building == floor);
        if (building != floor)
        {
            create.Errors.Select(error => error.PropertyName).ShouldBe(["FloorId"]);
            update.Errors.Select(error => error.PropertyName).ShouldBe(["FloorId"]);
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public void EmptyIdsShouldRetainTheirFieldErrors(bool emptyBuilding)
    {
        var buildingId = emptyBuilding ? Guid.Empty : Guid.NewGuid();
        var floorId = emptyBuilding ? Guid.NewGuid() : Guid.Empty;
        var create = new CreateRoomCommandValidator().Validate(
            new CreateRoomCommand(
                Guid.NewGuid(),
                buildingId,
                floorId,
                "R",
                "Studio",
                null,
                0,
                1,
                "available"
            )
        );
        var update = new UpdateRoomCommandValidator().Validate(
            new UpdateRoomCommand(
                Guid.NewGuid(),
                Guid.NewGuid(),
                "Studio",
                null,
                0,
                1,
                buildingId,
                floorId,
                1
            )
        );
        var field = emptyBuilding ? "BuildingId" : "FloorId";
        create.Errors.Select(error => error.PropertyName).ShouldBe([field]);
        update.Errors.Select(error => error.PropertyName).ShouldBe([field]);
    }

    [TestCase(false, false, false)]
    [TestCase(false, true, false)]
    [TestCase(false, false, true)]
    [TestCase(false, true, true)]
    [TestCase(true, false, false)]
    [TestCase(true, true, false)]
    [TestCase(true, false, true)]
    [TestCase(true, true, true)]
    public void IndependentFilterShouldRejectOnlyContradictoryLocationIds(
        bool independentOnly,
        bool building,
        bool floor
    )
    {
        var result = new GetPropertyRoomsQueryValidator().Validate(
            new GetPropertyRoomsQuery(
                Guid.NewGuid(),
                building ? Guid.NewGuid() : null,
                floor ? Guid.NewGuid() : null,
                IndependentOnly: independentOnly
            )
        );
        result.IsValid.ShouldBe(!independentOnly || (!building && !floor));
        if (!result.IsValid)
        {
            result.Errors.Select(error => error.PropertyName).ShouldBe(["IndependentOnly"]);
        }
    }
}
