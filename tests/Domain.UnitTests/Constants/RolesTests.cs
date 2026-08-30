using BHMS_Backend.Domain.Constants;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Domain.UnitTests.Constants;

public class RolesTests
{
    [Test]
    public void ShouldExposeTheDefaultRoleProfiles()
    {
        Roles.DefaultProfiles.ShouldBe([
            Roles.Owner,
            Roles.Manager,
            Roles.CashierAccountant,
        ], ignoreOrder: true);
    }
}
