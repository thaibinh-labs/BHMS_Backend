using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Constants;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Common.Security;

public class CapabilityCatalogTests
{
    [Test]
    public void CatalogShouldContainUniqueStableKeys()
    {
        CapabilityCatalog.All.Count.ShouldBe(21);
        CapabilityCatalog.KnownKeys.Count.ShouldBe(CapabilityCatalog.All.Count);
        CapabilityCatalog.KnownKeys.ShouldAllBe(capability =>
            capability == capability.ToLowerInvariant()
            && capability.Contains('.'));
    }

    [Test]
    public void DefaultProfilesShouldMatchTheMg06Baseline()
    {
        var mappings = CapabilityCatalog.DefaultRoleMappings;

        mappings.Keys.ShouldBe(Roles.DefaultProfiles, ignoreOrder: true);
        mappings[Roles.Owner].ShouldBe(CapabilityCatalog.KnownKeys, ignoreOrder: true);
        mappings[Roles.Manager].ShouldNotContain(Capabilities.AccessUsersManage);
        mappings[Roles.Manager].ShouldNotContain(Capabilities.InvoiceCorrect);
        mappings[Roles.CashierAccountant].ShouldContain(Capabilities.PaymentRecord);
        mappings[Roles.CashierAccountant].ShouldNotContain(Capabilities.PaymentCorrect);
        CapabilityCatalog.CriticalOwnerKeys.ShouldBe(
            [Capabilities.AccessUsersManage, Capabilities.AccessRolesManage],
            ignoreOrder: true);
    }
}
