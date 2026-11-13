using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static BHMS_Backend.Application.FunctionalTests.Infrastructure.CapabilityAuthorizationTests;

namespace BHMS_Backend.Application.FunctionalTests.Infrastructure;

public sealed class PropertyScopePolicyTests : TestBase
{
    [Test]
    public async Task ResolverShouldIgnoreLegacyGlobalStaffUnionsAndInactiveMembershipsAndAccounts()
    {
        var owner = await UserAsync("scope-owner", Roles.Owner);
        var staff = await UserAsync("scope-staff", Roles.Manager, Roles.CashierAccountant);
        var a = await PropertyAsync("SCOPE-A");
        var b = await PropertyAsync("SCOPE-B");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IAccessService>();
        var resolver = scope.ServiceProvider.GetRequiredService<IPropertyScopeResolver>();
        (await resolver.ResolveAsync(staff)).PropertyIds.ShouldBeEmpty();
        var manager = await RoleAsync(scope, Roles.Manager);
        (
            await service.SetUserAccessAsync(
                owner,
                staff,
                await service.GetAccessVersionAsync(staff),
                false,
                [new(a, manager.Id, []), new(b, manager.Id, [])]
            )
        ).ShouldSucceed();
        (
            await service.SetMemberAccessAsync(
                owner,
                a,
                staff,
                await service.GetAccessVersionAsync(staff),
                null,
                []
            )
        ).ShouldSucceed();
        (await resolver.ResolveAsync(staff)).PropertyIds.ShouldBe(new HashSet<Guid> { b });
        (await service.GetCapabilitiesAsync(staff)).ShouldBeEmpty();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByIdAsync(staff.ToString());
        user.ShouldNotBeNull();
        user.IsActive = false;
        (await userManager.UpdateAsync(user)).Succeeded.ShouldBeTrue();
        (await resolver.ResolveAsync(staff)).PropertyIds.ShouldBeEmpty();
        (await resolver.ResolveAsync(owner)).HasGlobalAccess.ShouldBeTrue();
    }

    [Test]
    public async Task WrongPropertyRoleAndOwnerMembershipShouldBeRejected()
    {
        var owner = await UserAsync("scope-owner-a", Roles.Owner);
        var otherOwner = await UserAsync("scope-owner-b", Roles.Owner);
        var staff = await UserAsync("scope-target");
        var p = await PropertyAsync("SCOPE-P");
        var q = await PropertyAsync("SCOPE-Q");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IAccessService>();
        var local = (
            await service.CreatePropertyRoleAsync(owner, p, "Reader", [Capabilities.PropertyRead])
        ).ShouldSucceed();
        (
            await service.SetUserAccessAsync(
                owner,
                staff,
                service.GetAccessVersionAsync(staff).GetAwaiter().GetResult(),
                false,
                [new(q, local.Id, [])]
            )
        ).Error.Kind.ShouldBe(ApplicationErrorKind.Validation);
        (
            await service.SetMemberAccessAsync(
                owner,
                p,
                otherOwner,
                service.GetAccessVersionAsync(otherOwner).GetAwaiter().GetResult(),
                local.Id,
                []
            )
        ).Error.Kind.ShouldBe(ApplicationErrorKind.Forbidden);
        (
            await service.SetUserAccessAsync(
                owner,
                staff,
                service.GetAccessVersionAsync(staff).GetAwaiter().GetResult(),
                false,
                [new(Guid.NewGuid(), local.Id, [])]
            )
        ).Error.Kind.ShouldBe(ApplicationErrorKind.NotFound);
    }

    [Test]
    public async Task ReadAndWritePathsShouldAgreeOnWhichMembershipsAreEligible()
    {
        var owner = await UserAsync("eligible-owner", Roles.Owner);
        var staff = await UserAsync("eligible-staff");
        var p = await PropertyAsync("ELIGIBLE-P");
        var q = await PropertyAsync("ELIGIBLE-Q");
        var r = await PropertyAsync("ELIGIBLE-R");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IAccessService>();
        var local = (
            await service.CreatePropertyRoleAsync(owner, p, "Reader", [Capabilities.PropertyRead])
        ).ShouldSucceed();
        var manager = await RoleAsync(scope, Roles.Manager);
        (
            await service.SetUserAccessAsync(
                owner,
                staff,
                await service.GetAccessVersionAsync(staff),
                false,
                [new(p, local.Id, []), new(r, manager.Id, [])]
            )
        ).ShouldSucceed();
        // A P-local role on a Q membership can only arrive by raw SQL (the save guard refuses it);
        // both read paths must still ignore it.
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        context.UserPropertyScopes.Add(
            new UserPropertyScope(staff, q, local.Id, owner, DateTimeOffset.UtcNow)
        );
        await Should.ThrowAsync<InvalidOperationException>(() => context.SaveChangesAsync());
        context.ChangeTracker.Clear();
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "UserPropertyScopes" ("UserId", "PropertyId", "RoleId", "IsActive", "CreatedAtUtc", "CreatedByUserId", "LastModifiedAtUtc", "LastModifiedByUserId")
            VALUES ({staff}, {q}, {local.Id}, true, now(), {owner}, now(), {owner})
            """
        );

        var readable = (
            await service.GetPropertyScopeAsync(staff, Capabilities.PropertyRead)
        ).PropertyIds;

        readable.ShouldBe(new HashSet<Guid> { p, r }, ignoreOrder: true);
        foreach (var property in new[] { p, q, r })
        {
            (await service.GetPropertyAccessAsync(staff, property)).IsSuccess.ShouldBe(
                readable.Contains(property),
                property.ToString()
            );
        }
    }

    [Test]
    public async Task AccessWritesThatChangeNothingShouldKeepTheSession()
    {
        var owner = await UserAsync("noop-owner", Roles.Owner);
        var staff = await UserAsync("noop-staff");
        var p = await PropertyAsync("NOOP-P");
        var q = await PropertyAsync("NOOP-Q");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IAccessService>();
        var manager = await RoleAsync(scope, Roles.Manager);
        PropertyAccessAssignment[] assignments = [new(p, manager.Id, [])];
        (
            await service.SetUserAccessAsync(
                owner,
                staff,
                await service.GetAccessVersionAsync(staff),
                false,
                assignments
            )
        ).ShouldSucceed();
        var granted = await service.GetAccessVersionAsync(staff);

        (
            await service.SetUserAccessAsync(owner, staff, granted, false, assignments)
        ).ShouldSucceed();
        (await service.GetAccessVersionAsync(staff)).ShouldBe(granted);
        (
            await service.SetMemberAccessAsync(owner, p, staff, granted, manager.Id, [])
        ).ShouldSucceed();
        (await service.GetAccessVersionAsync(staff)).ShouldBe(granted);

        (
            await service.SetUserAccessAsync(
                owner,
                staff,
                granted,
                false,
                [.. assignments, new(q, manager.Id, [])]
            )
        ).ShouldSucceed();
        (await service.GetAccessVersionAsync(staff)).ShouldNotBe(granted);
    }

    [Test]
    public async Task StorageShouldEnforceOneMembershipAndRestrictiveRolePropertyRelationships()
    {
        var owner = await UserAsync("storage-owner", Roles.Owner);
        var staff = await UserAsync("storage-staff");
        var p = await PropertyAsync("STORAGE");
        Guid roleId;
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IAccessService>();
            var role = await RoleAsync(scope, Roles.Manager);
            roleId = role.Id;
            (
                await service.SetUserAccessAsync(
                    owner,
                    staff,
                    await service.GetAccessVersionAsync(staff),
                    false,
                    [new(p, role.Id, [])]
                )
            ).ShouldSucceed();
        }
        using (var duplicate = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var context = duplicate.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var row = new UserPropertyScope(staff, p, roleId, owner, DateTimeOffset.UtcNow);
            context.UserPropertyScopes.Add(row);
            await Should.ThrowAsync<DbUpdateException>(() => context.SaveChangesAsync());
        }
        using (var missing = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var context = missing.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var row = new UserPropertyScope(
                staff,
                Guid.NewGuid(),
                roleId,
                owner,
                DateTimeOffset.UtcNow
            );
            context.UserPropertyScopes.Add(row);
            await Should.ThrowAsync<DbUpdateException>(() => context.SaveChangesAsync());
        }
        using var deletion = FunctionalTestSetup.ScopeFactory.CreateScope();
        var deleteContext = deletion.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        deleteContext.Properties.Remove(
            await deleteContext.Properties.SingleAsync(item => item.Id == p)
        );
        await Should.ThrowAsync<DbUpdateException>(() => deleteContext.SaveChangesAsync());
    }
}
