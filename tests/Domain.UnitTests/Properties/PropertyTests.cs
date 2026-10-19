using BHMS_Backend.Domain.Properties;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Domain.UnitTests.Properties;

public class PropertyTests
{
    [Test]
    public void CreateShouldNormalizeBusinessDataAndStartActive()
    {
        var property = Property.Create(
            "  p-01  ",
            "  Green House  ",
            "   ",
            "  Near the university  "
        );

        property.Id.Version.ShouldBe(7);
        property.Code.Value.ShouldBe("p-01");
        property.Code.NormalizedValue.ShouldBe("P-01");
        property.Name.ShouldBe("Green House");
        property.Address.ShouldBeNull();
        property.Description.ShouldBe("Near the university");
        property.Status.ShouldBe(PropertyStatus.Active);
        property.Version.ShouldBe(0u);
    }

    [Test]
    public void BusinessCodeEqualityShouldUseTheNormalizedValue()
    {
        BusinessCode.Create(" p-01 ").ShouldBe(BusinessCode.Create("P-01"));
    }

    [TestCase("")]
    [TestCase("   ")]
    [TestCase("P\n01")]
    public void CreateShouldRejectInvalidCode(string code)
    {
        Should.Throw<ArgumentException>(() => Property.Create(code, "Green House"));
    }

    [Test]
    public void CreateShouldRejectNullCode()
    {
        Should.Throw<ArgumentException>(() => Property.Create(null!, "Green House"));
    }

    [Test]
    public void CreateShouldRejectCodeOverTheLimit()
    {
        Should.Throw<ArgumentException>(() =>
            Property.Create(new string('P', BusinessCode.MaxLength + 1), "Green House")
        );
    }

    [TestCase("")]
    [TestCase("   ")]
    public void CreateShouldRejectMissingName(string name)
    {
        Should.Throw<ArgumentException>(() => Property.Create("P-01", name));
    }

    [Test]
    public void CreateShouldRejectNullName()
    {
        Should.Throw<ArgumentException>(() => Property.Create("P-01", null!));
    }

    [Test]
    public void CreateShouldRejectTextOverItsLimit()
    {
        Should.Throw<ArgumentException>(() =>
            Property.Create("P-01", new string('N', Property.NameMaxLength + 1))
        );
        Should.Throw<ArgumentException>(() =>
            Property.Create("P-01", "Name", new string('A', Property.AddressMaxLength + 1))
        );
        Should.Throw<ArgumentException>(() =>
            Property.Create(
                "P-01",
                "Name",
                description: new string('D', Property.DescriptionMaxLength + 1)
            )
        );
    }

    [Test]
    public void LifecycleShouldAllowOnlyActiveInactiveTransitions()
    {
        var property = Property.Create("P-01", "Green House");

        property.Deactivate().ShouldBe(LifecycleTransitionOutcome.Succeeded);
        property.Status.ShouldBe(PropertyStatus.Inactive);
        property.Deactivate().ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
        property.Reactivate().ShouldBe(LifecycleTransitionOutcome.Succeeded);
        property.Status.ShouldBe(PropertyStatus.Active);
        property.Reactivate().ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
        property.Status.ShouldBe(PropertyStatus.Active);
    }

    [Test]
    public void UpdateDetailsShouldNormalizeEditableFieldsWithoutChangingCode()
    {
        var property = Property.Create("P-01", "Original");

        property.UpdateDetails(" Updated ", " ", " Description ");

        property.Name.ShouldBe("Updated");
        property.Address.ShouldBeNull();
        property.Description.ShouldBe("Description");
        property.Code.Value.ShouldBe("P-01");
        Should.Throw<ArgumentException>(() => property.UpdateDetails(" ", null, null));
        Should.Throw<ArgumentException>(() =>
            property.UpdateDetails(
                "A second name",
                null,
                new string('D', Property.DescriptionMaxLength + 1)
            )
        );
        property.Name.ShouldBe("Updated");
        property.Description.ShouldBe("Description");
    }
}
