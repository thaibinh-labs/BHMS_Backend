using BHMS_Backend.Domain.Common;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Domain.UnitTests.Common;

public sealed class TextRulesTests
{
    [TestCase(null, null)]
    [TestCase("", null)]
    [TestCase("   ", null)]
    [TestCase("  a b  ", "a b")]
    public void OptionalShouldTrimAndTurnBlankIntoNull(string? value, string? expected) =>
        TextRules.Optional(value).ShouldBe(expected);

    [Test]
    public void LengthsShouldCountCodePointsAfterTrimming()
    {
        var astral = string.Concat(Enumerable.Repeat("😀", 200));
        astral.Length.ShouldBe(400);
        TextRules.FitsAfterTrimming($"  {astral}  ", 200).ShouldBeTrue();
        TextRules.FitsAfterTrimming(astral + "a", 200).ShouldBeFalse();
        TextRules.IsRequired(astral, 200).ShouldBeTrue();
    }

    [TestCase("line\nbreak", true, true)]
    [TestCase("line\r\nbreak", true, true)]
    [TestCase("line\rbreak", true, false)]
    [TestCase("line\nbreak", false, false)]
    [TestCase("tab\tinside", true, false)]
    [TestCase("   ", false, true)]
    [TestCase("  padded\n", false, false)]
    public void ControlCharactersShouldBeRejectedExceptApprovedNewlines(
        string value,
        bool allowNewlines,
        bool valid
    ) => TextRules.IsOptional(value, 100, allowNewlines).ShouldBe(valid);

    [TestCase(null, false)]
    [TestCase("", false)]
    [TestCase("   ", false)]
    [TestCase("name", true)]
    [TestCase("na\u0007me", false)]
    public void RequiredShouldRejectBlankAndControlCharacters(string? value, bool valid) =>
        TextRules.IsRequired(value, 100).ShouldBe(valid);
}
