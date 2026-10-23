using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Domain.UnitTests.Properties;

public sealed class CanonicalValueTests
{
    [TestCase("active", PropertyStatus.Active)]
    [TestCase("inactive", PropertyStatus.Inactive)]
    public void PropertyCanonicalValuesShouldRoundTrip(string value, PropertyStatus expected)
    {
        PropertyStatusExtensions.TryFromCanonicalValue(value, out var actual).ShouldBeTrue();
        actual.ShouldBe(expected);
        actual.ToCanonicalValue().ShouldBe(value);
        PropertyStatusExtensions.FromCanonicalValue(value).ShouldBe(expected);
    }

    [TestCase("available", RoomStatus.Available, true)]
    [TestCase("inactive", RoomStatus.Inactive, true)]
    [TestCase("pending_move_in", RoomStatus.PendingMoveIn, false)]
    [TestCase("occupied", RoomStatus.Occupied, false)]
    public void RoomCanonicalValuesShouldRetainDistinctInitialStatePolicy(
        string value,
        RoomStatus expected,
        bool initial
    )
    {
        RoomStatusExtensions.TryFromCanonicalValue(value, out var actual).ShouldBeTrue();
        actual.ShouldBe(expected);
        actual.ToCanonicalValue().ShouldBe(value);
        RoomStatusExtensions.FromCanonicalValue(value).ShouldBe(expected);
        Room.IsAllowedInitialStatus(actual).ShouldBe(initial);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("Active")]
    [TestCase("INACTIVE")]
    [TestCase(" inactive ")]
    [TestCase("unknown")]
    public void CanonicalParsersShouldRejectUnknownAndNoncanonicalInput(string? value)
    {
        PropertyStatusExtensions.TryFromCanonicalValue(value, out _).ShouldBeFalse();
        RoomStatusExtensions.TryFromCanonicalValue(value, out _).ShouldBeFalse();
        Should.Throw<ArgumentException>(() => PropertyStatusExtensions.FromCanonicalValue(value!));
        Should.Throw<ArgumentException>(() => RoomStatusExtensions.FromCanonicalValue(value!));
    }

    [Test]
    public void SharedBusinessVocabularyShouldPreserveExistingSpellings()
    {
        StatusValues.Active.ShouldBe("active");
        StatusValues.Inactive.ShouldBe("inactive");
        CurrencyCodes.Vnd.ShouldBe("VND");
        Money.Create(0, CurrencyCodes.Vnd).Amount.ShouldBe(0);
        Room.IsAllowedInitialStatus((RoomStatus)99).ShouldBeFalse();
    }

    [TestCase(null, false)]
    [TestCase("", false)]
    [TestCase("  ", false)]
    [TestCase(" label ", true)]
    [TestCase("label\n", false)]
    [TestCase("la\tbel", false)]
    public void RoomTypePredicateAndDomainGuardShouldAgree(string? value, bool valid)
    {
        Room.IsValidTypeLabel(value).ShouldBe(valid);
        Func<Room> create = () =>
            Room.Create(
                Guid.NewGuid(),
                null,
                null,
                "R",
                value!,
                null,
                Money.Create(0),
                1,
                RoomStatus.Available
            );
        if (valid)
        {
            create().TypeLabel.ShouldBe("label");
        }
        else
        {
            Should.Throw<ArgumentException>(create).ParamName.ShouldBe("typeLabel");
        }
    }

    [Test]
    public void LocationPredicateShouldPreserveOptionalHierarchyAndEmptyIdRejection()
    {
        Room.IsValidLocation(null, null).ShouldBeTrue();
        Room.IsValidLocation(Guid.NewGuid(), null).ShouldBeTrue();
        Room.IsValidLocation(Guid.NewGuid(), Guid.NewGuid()).ShouldBeTrue();
        Room.IsValidLocation(null, Guid.NewGuid()).ShouldBeFalse();
        Room.IsValidLocation(Guid.Empty, null).ShouldBeFalse();
        Room.IsValidLocation(Guid.NewGuid(), Guid.Empty).ShouldBeFalse();
    }
}
