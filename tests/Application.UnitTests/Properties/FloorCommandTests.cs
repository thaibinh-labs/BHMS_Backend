using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.CreateFloor;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.SetFloorStatus;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.UpdateFloor;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Queries.GetFloors;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Properties;

public sealed class FloorCommandTests
{
    [TestCase(typeof(CreateFloorCommand))]
    [TestCase(typeof(UpdateFloorCommand))]
    [TestCase(typeof(SetFloorStatusCommand))]
    public void FloorMutationsShouldUseContextualManageAndStableIdentity(Type requestType)
    {
        var attribute = requestType
            .GetCustomAttributes(typeof(AuthorizeAttribute), true)
            .Cast<AuthorizeAttribute>()
            .Single();
        attribute.Scope.ShouldBe(AuthorizationScope.Property);
        attribute.Capability.ShouldBe(Capabilities.PropertyManage);
        if (requestType != typeof(CreateFloorCommand))
        {
            requestType.GetProperties().Select(property => property.Name).ShouldNotContain("Code");
        }
    }

    [Test]
    public async Task ValidatorsShouldRejectMissingBuildingInvalidDisplayOrderAndVersions()
    {
        var create = await new CreateFloorCommandValidator().ValidateAsync(
            new CreateFloorCommand(Guid.NewGuid(), Guid.Empty, "", "", -1)
        );
        create
            .Errors.Select(error => error.PropertyName)
            .ShouldBe(["BuildingId", "Code", "Name", "DisplayOrder"], ignoreOrder: true);
        (
            await new UpdateFloorCommandValidator().ValidateAsync(
                new UpdateFloorCommand(
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    "Name",
                    -1,
                    0
                )
            )
        ).IsValid.ShouldBeFalse();
        (
            await new SetFloorStatusCommandValidator().ValidateAsync(
                new SetFloorStatusCommand(
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    false,
                    new string('R', 501),
                    0
                )
            )
        ).IsValid.ShouldBeFalse();
        (
            await new GetFloorsQueryValidator().ValidateAsync(
                new GetFloorsQuery(Guid.NewGuid(), Guid.Empty, null, "unknown")
                {
                    Page = int.MaxValue,
                    PageSize = 101,
                }
            )
        ).IsValid.ShouldBeFalse();
    }
}
