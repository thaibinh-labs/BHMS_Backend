using BHMS_Backend.Domain.Common;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Domain.UnitTests.Common;

public sealed class TextGuardTests
{
    [Test]
    public void RequiredShouldReturnTheTrimmedValue() =>
        TextGuard.Required("  Tro 01  ", 10, "name").ShouldBe("Tro 01");

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    [TestCase("too long value")]
    [TestCase("bad\tvalue")]
    public void RequiredShouldRejectBlankLongOrControlText(string? value) =>
        Should
            .Throw<ArgumentException>(() => TextGuard.Required(value, 10, "name"))
            .ParamName.ShouldBe("name");

    [TestCase(null)]
    [TestCase("   ")]
    public void OptionalShouldTurnBlankIntoNull(string? value) =>
        TextGuard.Optional(value, 10, "note").ShouldBeNull();

    [Test]
    public void OptionalShouldTrimAndStillRejectLongOrControlText()
    {
        TextGuard.Optional("  a  ", 10, "note").ShouldBe("a");
        Should.Throw<ArgumentException>(() => TextGuard.Optional("too long value", 10, "note"));
        Should.Throw<ArgumentException>(() => TextGuard.Optional("bad\u0007", 10, "note"));
    }
}
