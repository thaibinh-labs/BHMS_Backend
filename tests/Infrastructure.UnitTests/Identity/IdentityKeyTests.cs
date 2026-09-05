using BHMS_Backend.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Infrastructure.UnitTests.Identity;

public class IdentityKeyTests
{
    [Test]
    public void UserAndRoleShouldCreateVersion7GuidIds()
    {
        var user = new ApplicationUser();
        var role = new ApplicationRole();

        user.Id.ShouldNotBe(Guid.Empty);
        user.Id.Version.ShouldBe(7);
        role.Id.ShouldNotBe(Guid.Empty);
        role.Id.Version.ShouldBe(7);
    }

    [Test]
    public void UserRoleForeignKeysShouldUseGuid()
    {
        typeof(ApplicationUserRole).BaseType.ShouldBe(typeof(IdentityUserRole<Guid>));
    }
}
