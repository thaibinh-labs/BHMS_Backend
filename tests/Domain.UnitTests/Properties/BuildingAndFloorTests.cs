using BHMS_Backend.Domain.Properties;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Domain.UnitTests.Properties;

public class BuildingAndFloorTests
{
    [Test]
    public void BuildingCreationNormalizesCodeAndNameAndStartsActive()
    {
        var propertyId = Guid.CreateVersion7();
        var building = Building.Create(propertyId, " b-01 ", " Lobby ");
        building.PropertyId.ShouldBe(propertyId);
        building.Code.Value.ShouldBe("b-01");
        building.Code.NormalizedValue.ShouldBe("B-01");
        building.Name.ShouldBe("Lobby");
        building.Status.ShouldBe(PropertyStatus.Active);
        building.Id.Version.ShouldBe(7);
    }

    [Test]
    public void FloorIsBoundToItsPropertyAndBuildingAndHasIndependentLifecycle()
    {
        var propertyId = Guid.CreateVersion7();
        var buildingId = Guid.CreateVersion7();
        var floor = Floor.Create(propertyId, buildingId, " 01 ", " First ");
        floor.PropertyId.ShouldBe(propertyId);
        floor.BuildingId.ShouldBe(buildingId);
        floor.Code.NormalizedValue.ShouldBe("01");
        floor.Name.ShouldBe("First");
        floor.Deactivate().ShouldBeTrue();
        floor.Deactivate().ShouldBeFalse();
        floor.Reactivate().ShouldBeTrue();
        floor.Reactivate().ShouldBeFalse();
    }

    [TestCase("")]
    [TestCase("   ")]
    [TestCase("Bad\nName")]
    public void HierarchyNamesRejectMissingOrControlText(string name)
    {
        Should.Throw<ArgumentException>(() => Building.Create(Guid.CreateVersion7(), "B1", name));
        Should.Throw<ArgumentException>(() => Floor.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), "F1", name));
    }
}
