using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Domain.Tenants;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Domain.UnitTests.Tenants;

public sealed class TenantStatusTests
{
    private static readonly DateTimeOffset s_now = new(2026, 11, 22, 3, 0, 0, TimeSpan.Zero);

    private static Tenant Create() =>
        Tenant.Create(
            Guid.NewGuid(),
            new TenantProfile("Nguyễn Văn An", "0901 234 567"),
            null,
            null,
            s_now
        );

    [Test]
    public void ATenantShouldGoInactiveAndBackAndARepeatShouldChangeNothing()
    {
        var tenant = Create();
        tenant.Status.ShouldBe(TenantStatus.Active);
        tenant.Reactivate(s_now).ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);

        tenant.Deactivate(s_now.AddHours(1)).ShouldBe(LifecycleTransitionOutcome.Succeeded);

        tenant.Status.ShouldBe(TenantStatus.Inactive);
        tenant.LastModified.ShouldBe(s_now.AddHours(1));
        tenant
            .Deactivate(s_now.AddHours(2))
            .ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
        tenant.LastModified.ShouldBe(s_now.AddHours(1));
        tenant.Reactivate(s_now.AddHours(3)).ShouldBe(LifecycleTransitionOutcome.Succeeded);
        tenant.Status.ShouldBe(TenantStatus.Active);
    }

    [Test]
    public void DeactivatingShouldKeepTheProfileAndTheLinks()
    {
        var propertyId = Guid.NewGuid();
        var tenant = Tenant.Create(
            propertyId,
            new TenantProfile("Nguyễn Văn An", "0901 234 567"),
            null,
            null,
            s_now
        );

        tenant.Deactivate(s_now);

        tenant.FullName.ShouldBe("Nguyễn Văn An");
        tenant.HasActiveLinkAt(propertyId).ShouldBeTrue();
    }
}
