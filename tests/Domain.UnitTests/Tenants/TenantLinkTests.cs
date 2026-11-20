using BHMS_Backend.Domain.Tenants;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Domain.UnitTests.Tenants;

public sealed class TenantLinkTests
{
    private static readonly DateTimeOffset s_now = new(2026, 11, 21, 3, 0, 0, TimeSpan.Zero);
    private static readonly Guid s_first = Guid.CreateVersion7();
    private static readonly Guid s_second = Guid.CreateVersion7();

    private static Tenant NewTenant() =>
        Tenant.Create(s_first, new TenantProfile("Nguyễn Văn An"), null, null, s_now);

    [Test]
    public void ANewTenantShouldNotBeShared()
    {
        var tenant = NewTenant();

        tenant.IsShared.ShouldBeFalse();
        tenant.ActiveLinkCount.ShouldBe(1);
    }

    [Test]
    public void LinkingToAnotherPropertyShouldMakeTheTenantSharedAndMoveTheRow()
    {
        var tenant = NewTenant();
        var later = s_now.AddHours(1);

        var link = tenant.LinkToProperty(s_second, later);

        link.PropertyId.ShouldBe(s_second);
        link.IsActive.ShouldBeTrue();
        tenant.IsShared.ShouldBeTrue();
        tenant.HasActiveLinkAt(s_second).ShouldBeTrue();
        tenant.LastModified.ShouldBe(later);
    }

    [Test]
    public void LinkingTwiceToTheSamePropertyShouldBeRejected()
    {
        var tenant = NewTenant();

        Should.Throw<InvalidOperationException>(() => tenant.LinkToProperty(s_first, s_now));
    }

    [Test]
    public void EndingALinkShouldKeepTheTenantSharedAndAllowLinkingAgain()
    {
        var tenant = NewTenant();
        tenant.LinkToProperty(s_second, s_now);

        tenant.EndLink(s_first, s_now.AddHours(1));

        tenant.HasActiveLinkAt(s_first).ShouldBeFalse();
        tenant.ActiveLinkCount.ShouldBe(1);
        tenant.IsShared.ShouldBeTrue();
        tenant.LinkToProperty(s_first, s_now.AddHours(2));
        tenant.ActiveLinkCount.ShouldBe(2);
        tenant.PropertyLinks.Count.ShouldBe(3);
    }

    [Test]
    public void TheLastActiveLinkAndAMissingLinkShouldNotBeEnded()
    {
        var tenant = NewTenant();

        Should.Throw<InvalidOperationException>(() => tenant.EndLink(s_first, s_now));
        Should.Throw<InvalidOperationException>(() => tenant.EndLink(s_second, s_now));
    }
}
