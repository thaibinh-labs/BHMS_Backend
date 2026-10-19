using BHMS_Backend.Domain.Properties;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Domain.UnitTests.Properties;

public sealed class BuildingTests
{
    [Test]
    public void CreateAndUpdateShouldPreserveIdentityAndNormalizeFields()
    {
        var propertyId = Guid.CreateVersion7();
        var building = Building.Create(propertyId, " b-01 ", " North block ");
        building.Id.Version.ShouldBe(7);
        building.PropertyId.ShouldBe(propertyId);
        building.Code.Value.ShouldBe("b-01");
        building.Code.NormalizedValue.ShouldBe("B-01");
        building.Name.ShouldBe("North block");
        building.Status.ShouldBe(PropertyStatus.Active);
        building.UpdateDetails(" South block ");
        building.Name.ShouldBe("South block");
        building.Code.Value.ShouldBe("b-01");
        building.PropertyId.ShouldBe(propertyId);
    }

    [TestCase("")]
    [TestCase(" ")]
    [TestCase("bad\nname")]
    public void InvalidNamesShouldBeRejectedWithoutPartialMutation(string name)
    {
        var building = Building.Create(Guid.NewGuid(), "B", "Original");
        Should.Throw<ArgumentException>(() => building.UpdateDetails(name));
        building.Name.ShouldBe("Original");
        Should.Throw<ArgumentException>(() => Building.Create(Guid.NewGuid(), "B", name));
    }

    [Test]
    public void CreateShouldRejectMissingParentAndInvalidFields()
    {
        Should.Throw<ArgumentException>(() => Building.Create(Guid.Empty, "B", "Name"));
        Should.Throw<ArgumentException>(() => Building.Create(Guid.NewGuid(), null!, "Name"));
        Should.Throw<ArgumentException>(() =>
            Building.Create(Guid.NewGuid(), new string('B', 33), "Name")
        );
        Should.Throw<ArgumentException>(() => Building.Create(Guid.NewGuid(), "B", null!));
        Should.Throw<ArgumentException>(() =>
            Building.Create(Guid.NewGuid(), "B", new string('N', 201))
        );
    }

    [Test]
    public void LifecycleShouldRejectRepeatedTransitions()
    {
        var building = Building.Create(Guid.NewGuid(), "B", "Name");
        building.Reactivate().ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
        building.Deactivate().ShouldBe(LifecycleTransitionOutcome.Succeeded);
        building.Status.ShouldBe(PropertyStatus.Inactive);
        building.Deactivate().ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
        building.Reactivate().ShouldBe(LifecycleTransitionOutcome.Succeeded);
        building.Status.ShouldBe(PropertyStatus.Active);
    }
}
