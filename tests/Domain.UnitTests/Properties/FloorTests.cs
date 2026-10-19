using BHMS_Backend.Domain.Properties;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Domain.UnitTests.Properties;

public sealed class FloorTests
{
    [Test]
    public void CreateAndUpdateShouldNormalizeFieldsAndPreserveParentIdentity()
    {
        var propertyId = Guid.NewGuid();
        var buildingId = Guid.NewGuid();
        var floor = Floor.Create(propertyId, buildingId, " f-01 ", " First floor ", 0);
        floor.Id.Version.ShouldBe(7);
        floor.PropertyId.ShouldBe(propertyId);
        floor.BuildingId.ShouldBe(buildingId);
        floor.Code.Value.ShouldBe("f-01");
        floor.NormalizedCode.ShouldBe("F-01");
        floor.Name.ShouldBe("First floor");
        floor.DisplayOrder.ShouldBe(0);
        floor.Status.ShouldBe(PropertyStatus.Active);
        floor.UpdateDetails(" Ground floor ", null);
        floor.Name.ShouldBe("Ground floor");
        floor.DisplayOrder.ShouldBeNull();
        floor.Code.Value.ShouldBe("f-01");
        floor.BuildingId.ShouldBe(buildingId);
    }

    [TestCase("")]
    [TestCase(" ")]
    [TestCase("bad\nname")]
    public void InvalidNamesShouldNotPartiallyMutateFloor(string name)
    {
        var floor = Floor.Create(Guid.NewGuid(), Guid.NewGuid(), "F", "Original", 2);
        Should.Throw<ArgumentException>(() => floor.UpdateDetails(name, 3));
        floor.Name.ShouldBe("Original");
        floor.DisplayOrder.ShouldBe(2);
    }

    [Test]
    public void InvalidDisplayOrderAndParentsShouldBeRejected()
    {
        var propertyId = Guid.NewGuid();
        var buildingId = Guid.NewGuid();
        Should.Throw<ArgumentException>(() => Floor.Create(Guid.Empty, buildingId, "F", "Name"));
        Should.Throw<ArgumentException>(() => Floor.Create(propertyId, Guid.Empty, "F", "Name"));
        Should.Throw<ArgumentException>(() =>
            Floor.Create(propertyId, buildingId, "F", "Name", -1)
        );
        Should.Throw<ArgumentException>(() =>
            Floor.Create(propertyId, buildingId, "bad\ncode", "Name")
        );
        Should.Throw<ArgumentException>(() =>
            Floor.Create(propertyId, buildingId, new string('F', 33), "Name")
        );
        Should.Throw<ArgumentException>(() =>
            Floor.Create(propertyId, buildingId, "F", new string('N', 201))
        );
        var floor = Floor.Create(propertyId, buildingId, "F", "Original", 1);
        Should.Throw<ArgumentException>(() => floor.UpdateDetails("Changed", -1));
        floor.Name.ShouldBe("Original");
        floor.DisplayOrder.ShouldBe(1);
    }

    [Test]
    public void LifecycleShouldRejectRepeatedTransitions()
    {
        var floor = Floor.Create(Guid.NewGuid(), Guid.NewGuid(), "F", "Name");
        floor.Reactivate().ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
        floor.Deactivate().ShouldBe(LifecycleTransitionOutcome.Succeeded);
        floor.Status.ShouldBe(PropertyStatus.Inactive);
        floor.Deactivate().ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
        floor.Reactivate().ShouldBe(LifecycleTransitionOutcome.Succeeded);
        floor.Status.ShouldBe(PropertyStatus.Active);
    }
}
