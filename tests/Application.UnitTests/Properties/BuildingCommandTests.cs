using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.CreateBuilding;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.SetBuildingStatus;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.UpdateBuilding;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Queries.GetBuildings;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Properties;

public sealed class BuildingCommandTests
{
    [TestCase(typeof(CreateBuildingCommand))]
    [TestCase(typeof(UpdateBuildingCommand))]
    [TestCase(typeof(SetBuildingStatusCommand))]
    public void MutationsShouldRequireContextualManageAndImmutableCodeOnUpdate(Type requestType)
    {
        var attribute = requestType
            .GetCustomAttributes(typeof(AuthorizeAttribute), true)
            .Cast<AuthorizeAttribute>()
            .Single();
        attribute.Scope.ShouldBe(AuthorizationScope.Property);
        attribute.Capability.ShouldBe(Capabilities.PropertyManage);
        if (requestType != typeof(CreateBuildingCommand))
        {
            requestType.GetProperties().Select(property => property.Name).ShouldNotContain("Code");
        }
    }

    [Test]
    public async Task ValidatorsShouldRejectInvalidFieldsVersionsAndPagination()
    {
        var create = await new CreateBuildingCommandValidator().ValidateAsync(
            new CreateBuildingCommand(Guid.Empty, "bad\ncode", new string('N', 201))
        );
        create
            .Errors.Select(error => error.PropertyName)
            .ShouldBe(["PropertyId", "Code", "Name"], ignoreOrder: true);
        (
            await new UpdateBuildingCommandValidator().ValidateAsync(
                new UpdateBuildingCommand(Guid.NewGuid(), Guid.Empty, "", 0)
            )
        ).IsValid.ShouldBeFalse();
        var lifecycle = await new SetBuildingStatusCommandValidator().ValidateAsync(
            new SetBuildingStatusCommand(Guid.NewGuid(), Guid.NewGuid(), false, "secret\nreason", 0)
        );
        lifecycle
            .Errors.Select(error => error.PropertyName)
            .ShouldBe(["Reason", "Version"], ignoreOrder: true);
        (
            await new GetBuildingsQueryValidator().ValidateAsync(
                new GetBuildingsQuery(Guid.NewGuid(), new string('S', 101), "unknown")
                {
                    Page = int.MaxValue,
                    PageSize = 101,
                }
            )
        ).IsValid.ShouldBeFalse();
    }
}
