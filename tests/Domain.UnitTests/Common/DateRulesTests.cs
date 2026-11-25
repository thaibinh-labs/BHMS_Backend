using BHMS_Backend.Domain.Common;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Domain.UnitTests.Common;

public sealed class DateRulesTests
{
    private static readonly DateOnly s_today = new(2026, 11, 25);

    [Test]
    public void NotInFutureShouldAllowTodayAndAbsentButNotTomorrow()
    {
        DateRules.IsNotInFuture(null, s_today).ShouldBeTrue();
        DateRules.IsNotInFuture(s_today.AddDays(-1), s_today).ShouldBeTrue();
        DateRules.IsNotInFuture(s_today, s_today).ShouldBeTrue();
        DateRules.IsNotInFuture(s_today.AddDays(1), s_today).ShouldBeFalse();
    }

    [Test]
    public void NotBeforeShouldAllowTheSameDayAndAnAbsentSide()
    {
        DateRules.IsNotBefore(s_today, s_today).ShouldBeTrue();
        DateRules.IsNotBefore(s_today.AddDays(1), s_today).ShouldBeTrue();
        DateRules.IsNotBefore(null, s_today).ShouldBeTrue();
        DateRules.IsNotBefore(s_today, null).ShouldBeTrue();
        DateRules.IsNotBefore(s_today.AddDays(-1), s_today).ShouldBeFalse();
    }

    [Test]
    public void BetweenShouldIncludeBothEnds()
    {
        DateRules.IsBetween(s_today, s_today, s_today).ShouldBeTrue();
        DateRules.IsBetween(s_today.AddDays(-1), s_today, s_today.AddDays(5)).ShouldBeFalse();
        DateRules.IsBetween(s_today.AddDays(6), s_today, s_today.AddDays(5)).ShouldBeFalse();
    }
}
