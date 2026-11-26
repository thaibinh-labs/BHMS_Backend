using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Application.FunctionalTests.Access;

public class CapabilityAuthorizationTests : TestBase
{
    private const string Password = "CapabilityTesting1234!";

    [Test]
    public async Task RolesAtDifferentPropertiesShouldRemainIsolated()
    {
        var owner = await UserAsync("owner", Roles.Owner);
        var staff = await UserAsync("staff", Roles.Manager, Roles.CashierAccountant);
        var a = await PropertyAsync("A");
        var b = await PropertyAsync("B");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IAccessReader>();
        var manager = await RoleAsync(scope, Roles.Manager);
        var cashier = await RoleAsync(scope, Roles.CashierAccountant);
        var assigned = (
            await service.SetUserAccessAsync(
                owner,
                staff,
                await service.GetAccessVersionAsync(staff),
                false,
                [new(a, manager.Id, []), new(b, cashier.Id, [])]
            )
        ).ShouldSucceed();
        var accessA = (await service.GetPropertyAccessAsync(staff, a)).ShouldSucceed();
        var accessB = (await service.GetPropertyAccessAsync(staff, b)).ShouldSucceed();
        accessA.EffectiveCapabilities.ShouldContain(Capabilities.PropertyManage);
        accessA.EffectiveCapabilities.ShouldContain(Capabilities.AuditRead);
        accessB.EffectiveCapabilities.ShouldNotContain(Capabilities.PropertyManage);
        accessB.EffectiveCapabilities.ShouldNotContain(Capabilities.AuditRead);
        accessA.ExtraCapabilities.ShouldBeEmpty();
        accessB.ExtraCapabilities.ShouldBeEmpty();
        (await service.GetCapabilitiesAsync(staff)).ShouldBeEmpty();
        (
            await service.SetUserAccessAsync(
                owner,
                staff,
                assigned.AccessVersion,
                false,
                [new(a, manager.Id, []), new(a, manager.Id, [])]
            )
        ).Error.Kind.ShouldBe(ApplicationErrorKind.Validation);
    }

    [Test]
    public async Task UnknownAndOwnerOnlyCapabilitiesShouldBeRejectedInMappingsAndGrants()
    {
        var owner = await UserAsync("catalog-owner", Roles.Owner);
        var staff = await UserAsync("catalog-staff");
        var p = await PropertyAsync("CATALOG");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IAccessReader>();
        foreach (
            var key in new[]
            {
                "unknown.capability",
                Capabilities.PropertyCreate,
                Capabilities.InvoiceCorrect,
                Capabilities.PaymentCorrect,
            }
        )
        {
            (
                await service.CreatePropertyRoleAsync(owner, p, "Forbidden", [key])
            ).Error.Kind.ShouldBe(ApplicationErrorKind.Validation);
            var cashier = await RoleAsync(scope, Roles.CashierAccountant);
            var revision = await service.GetAccessVersionAsync(staff);
            (
                await service.SetUserAccessAsync(
                    owner,
                    staff,
                    revision,
                    false,
                    [new(p, cashier.Id, [key])]
                )
            ).Error.Kind.ShouldBe(ApplicationErrorKind.Validation);
        }
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (
            await context.PermissionDefinitions.AnyAsync(item => item.Key == "unknown.capability")
        ).ShouldBeFalse();
        (await context.UserPropertyScopes.AnyAsync()).ShouldBeFalse();
    }

    [Test]
    public async Task ProtectedOwnerShouldRejectRenameDeletionAndCriticalCapabilityRemoval()
    {
        var owner = await UserAsync("protected-owner", Roles.Owner);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var role = await RoleAsync(scope, Roles.Owner);
        var service = scope.ServiceProvider.GetRequiredService<IAccessReader>();
        (
            await service.UpdateRoleAsync(
                owner,
                role.Id,
                role.AccessVersion,
                CapabilityCatalog
                    .DefaultRoleMappings[Roles.Owner]
                    .Where(key => key != Capabilities.AccessRolesManage)
                    .ToArray(),
                true
            )
        ).Error.Kind.ShouldBe(ApplicationErrorKind.Lifecycle);
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();
        await Should.ThrowAsync<InvalidOperationException>(() => roleManager.DeleteAsync(role));
        role.Name = "RenamedOwner";
        (await roleManager.UpdateAsync(role)).Succeeded.ShouldBeFalse();
    }

    [Test]
    public async Task ConcurrentOwnerDemotionsShouldKeepOneProtectedOwner()
    {
        var first = await UserAsync("owner-race-first", Roles.Owner);
        var second = await UserAsync("owner-race-second", Roles.Owner);
        var p = await PropertyAsync("OWNER-RACE");
        using var firstScope = FunctionalTestSetup.ScopeFactory.CreateScope();
        using var secondScope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var a = firstScope.ServiceProvider.GetRequiredService<IAccessReader>();
        var b = secondScope.ServiceProvider.GetRequiredService<IAccessReader>();
        var manager = await RoleAsync(firstScope, Roles.Manager);
        async Task<bool> Demote(IAccessReader service, Guid actor, Guid target)
        {
            var result = await service.SetUserAccessAsync(
                actor,
                target,
                await service.GetAccessVersionAsync(target),
                false,
                [new(p, manager.Id, [])]
            );
            if (result.IsFailure)
            {
                result.Error.Kind.ShouldBeOneOf(
                    ApplicationErrorKind.Forbidden,
                    ApplicationErrorKind.Lifecycle,
                    ApplicationErrorKind.Concurrency
                );
            }

            return result.IsSuccess;
        }
        var results = await Task.WhenAll(Demote(a, first, second), Demote(b, second, first));
        results.Count(success => success).ShouldBe(1);
        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var service = verify.ServiceProvider.GetRequiredService<IAccessReader>();
        new[]
        {
            await service.HasGlobalPropertyAccessAsync(first),
            await service.HasGlobalPropertyAccessAsync(second),
        }
            .Count(value => value)
            .ShouldBe(1);
    }

    [Test]
    public async Task StaleAccessVersionShouldFailWithoutOverwritingChanges()
    {
        var owner = await UserAsync("revision-owner", Roles.Owner);
        var staff = await UserAsync("revision-staff");
        var p = await PropertyAsync("REVISION");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IAccessReader>();
        var cashier = await RoleAsync(scope, Roles.CashierAccountant);
        var manager = await RoleAsync(scope, Roles.Manager);
        var before = await service.GetAccessVersionAsync(staff);
        (
            await service.SetUserAccessAsync(owner, staff, before, false, [new(p, cashier.Id, [])])
        ).ShouldSucceed();
        (
            await service.SetUserAccessAsync(owner, staff, before, false, [new(p, manager.Id, [])])
        ).Error.Kind.ShouldBe(ApplicationErrorKind.Concurrency);
        (await service.GetPropertyAccessAsync(staff, p))
            .ShouldSucceed()
            .EffectiveCapabilities.ShouldNotContain(Capabilities.PropertyManage);
    }

    internal static async Task<Guid> UserAsync(string name, params string[] roles)
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        await scope
            .ServiceProvider.GetRequiredService<ApplicationDbContextInitialiser>()
            .TrySeedAsync();
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser
        {
            UserName = name + "@local",
            Email = name + "@local",
            IsActive = true,
        };
        (await manager.CreateAsync(user, Password)).Succeeded.ShouldBeTrue();
        if (roles.Length > 0)
        {
            (await manager.AddToRolesAsync(user, roles)).Succeeded.ShouldBeTrue();
        }
        return user.Id;
    }

    internal static async Task<Guid> PropertyAsync(string code)
    {
        var property = Property.Create(code, code);
        await TestApp.AddAsync(property);
        return property.Id;
    }

    internal static Task<ApplicationRole> RoleAsync(IServiceScope scope, string name) =>
        scope
            .ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .Roles.SingleAsync(role => role.Name == name);
}
