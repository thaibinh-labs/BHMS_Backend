using BHMS_Backend.Application.Properties.Rooms.Commands.CreateRoom;
using BHMS_Backend.Application.Properties.Rooms.Queries.GetPropertyRooms;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Properties;

public sealed class CanonicalStatusValidationTests
{
    [TestCase("available", true, true)]
    [TestCase("inactive", true, true)]
    [TestCase("pending_move_in", false, true)]
    [TestCase("occupied", false, true)]
    [TestCase("", false, true)]
    [TestCase(null, false, true)]
    [TestCase("Available", false, false)]
    [TestCase(" inactive ", false, false)]
    [TestCase("active", false, false)]
    public void RoomCreationAndFilteringShouldPreserveTheirDifferentAcceptedStates(
        string? status,
        bool createAccepted,
        bool filterAccepted
    )
    {
        var propertyId = Guid.NewGuid();
        var command = new CreateRoomCommand(
            propertyId,
            null,
            null,
            "R",
            "Studio",
            null,
            0,
            1,
            status!
        );
        var creation = new CreateRoomCommandValidator().Validate(command);
        creation.IsValid.ShouldBe(createAccepted);
        if (!createAccepted)
        {
            creation.Errors.Single().PropertyName.ShouldBe("Status");
        }
        var query = new GetPropertyRoomsQuery(propertyId, Status: status);
        new GetPropertyRoomsQueryValidator().Validate(query).IsValid.ShouldBe(filterAccepted);
    }
}
