using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Application.FunctionalTests.Infrastructure;

public class CapabilityAuthorizationTests : TestBase
{
    private const string Password = "CapabilityTesting1234!";

    [Test]
    public async Task ManagerAndCustomRoleWithAdditiveGrantsShouldRemainIsolated()
    {
        var owner = await UserAsync("owner", Roles.Owner);
        var staff = await UserAsync("staff", Roles.Manager, Roles.CashierAccountant);
        var a = await PropertyAsync("A");
        var b = await PropertyAsync("B");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IAccessService>();
        var manager = await RoleAsync(scope, Roles.Manager);
        var custom = (
            await service.CreatePropertyRoleAsync(
                owner,
                b,
                "Front desk",
                [Capabilities.PropertyRead]
            )
        ).ShouldSucceed();
        (
            await service.SetUserAccessAsync(
                owner,
                staff,
                await service.GetAccessVersionAsync(staff),
                false,
                [new(a, manager.Id, []), new(b, custom.Id, [Capabilities.AuditRead])]
            )
        ).ShouldSucceed();
        var accessA = (await service.GetPropertyAccessAsync(staff, a)).ShouldSucceed();
        var accessB = (await service.GetPropertyAccessAsync(staff, b)).ShouldSucceed();
        accessA.EffectiveCapabilities.ShouldContain(Capabilities.PropertyManage);
        accessB.EffectiveCapabilities.ShouldNotContain(Capabilities.PropertyManage);
        accessB.EffectiveCapabilities.ShouldContain(Capabilities.AuditRead);
        accessA.ExtraCapabilities.ShouldBeEmpty();
        accessB.RoleName.ShouldBe("Front desk");
        (await service.GetCapabilitiesAsync(staff)).ShouldBeEmpty();
        var removed = (
            await service.SetMemberAccessAsync(
                owner,
                b,
                staff,
                accessB.AccessVersion,
                custom.Id,
                []
            )
        ).ShouldSucceed();
        removed.EffectiveCapabilities.ShouldBe([Capabilities.PropertyRead]);
        (
            await service.SetUserAccessAsync(
                owner,
                staff,
                removed.AccessVersion,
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
        var service = scope.ServiceProvider.GetRequiredService<IAccessService>();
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
    public async Task DelegatesShouldManageExistingMembersAndLocalRolesWithoutEscalation()
    {
        var owner = await UserAsync("delegate-owner", Roles.Owner);
        var admin = await UserAsync("delegate-admin");
        var staff = await UserAsync("delegate-staff");
        var newcomer = await UserAsync("delegate-newcomer");
        var p = await PropertyAsync("DELEGATE-P");
        var q = await PropertyAsync("DELEGATE-Q");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IAccessService>();
        var cashier = await RoleAsync(scope, Roles.CashierAccountant);
        var adminCaps = new[]
        {
            Capabilities.PropertyRead,
            Capabilities.AccessUsersManage,
            Capabilities.AccessRolesManage,
            Capabilities.AuditRead,
        };
        var adminRole = (
            await service.CreatePropertyRoleAsync(owner, p, "Administrator", adminCaps)
        ).ShouldSucceed();
        (
            await service.SetUserAccessAsync(
                owner,
                admin,
                await service.GetAccessVersionAsync(admin),
                false,
                [new(p, adminRole.Id, [])]
            )
        ).ShouldSucceed();
        (
            await service.SetUserAccessAsync(
                owner,
                staff,
                await service.GetAccessVersionAsync(staff),
                false,
                [new(p, cashier.Id, []), new(q, cashier.Id, [])]
            )
        ).ShouldSucceed();
        var local = (
            await service.CreatePropertyRoleAsync(admin, p, "Reader", [Capabilities.PropertyRead])
        ).ShouldSucceed();
        var delegated = (
            await service.SetMemberAccessAsync(
                admin,
                p,
                staff,
                await service.GetAccessVersionAsync(staff),
                local.Id,
                [Capabilities.AuditRead]
            )
        ).ShouldSucceed();
        delegated.EffectiveCapabilities.ShouldContain(Capabilities.AuditRead);
        ((await service.GetPropertyAccessAsync(staff, q)).ShouldSucceed()).RoleId.ShouldBe(
            cashier.Id
        );
        var members = (await service.GetUsersAsync(admin, p, null, 1, 20)).ShouldSucceed();
        members.Items.Select(item => item.Id).ShouldContain(staff);
        members.Items.Select(item => item.Id).ShouldNotContain(newcomer);
        (
            await service.SetMemberAccessAsync(
                admin,
                p,
                newcomer,
                service.GetAccessVersionAsync(newcomer).GetAwaiter().GetResult(),
                local.Id,
                []
            )
        ).Error.Kind.ShouldBe(ApplicationErrorKind.NotFound);
        (
            await service.CreatePropertyRoleAsync(admin, q, "Other", [Capabilities.PropertyRead])
        ).Error.Kind.ShouldBe(ApplicationErrorKind.NotFound);
        (await service.GetUsersAsync(admin, null, null, 1, 20)).Error.Kind.ShouldBe(
            ApplicationErrorKind.Forbidden
        );
        (
            await service.SetMemberAccessAsync(
                admin,
                p,
                staff,
                delegated.AccessVersion,
                local.Id,
                [Capabilities.PropertyManage]
            )
        ).Error.Kind.ShouldBe(ApplicationErrorKind.Forbidden);
        (
            await service.UpdateRoleAsync(
                admin,
                adminRole.Id,
                adminRole.Version,
                [Capabilities.PropertyRead, Capabilities.AccessUsersManage],
                true
            )
        ).Error.Kind.ShouldBe(ApplicationErrorKind.Forbidden);
        (
            await service.UpdateRoleAsync(
                admin,
                cashier.Id,
                cashier.AccessVersion,
                [Capabilities.PropertyRead],
                true
            )
        ).Error.Kind.ShouldBe(ApplicationErrorKind.Forbidden);
        (
            await service.SetMemberAccessAsync(
                admin,
                p,
                admin,
                service.GetAccessVersionAsync(admin).GetAwaiter().GetResult(),
                local.Id,
                []
            )
        ).Error.Kind.ShouldBe(ApplicationErrorKind.Forbidden);
        (
            await new UserAccountTestClient(scope.ServiceProvider).SetStatusAsync(
                admin,
                staff,
                false
            )
        ).Error.Kind.ShouldBe(
            BHMS_Backend.Application.Common.Results.ApplicationErrorKind.Forbidden
        );
    }

    [Test]
    public async Task ProtectedOwnerShouldRejectRenameDeletionAndCriticalCapabilityRemoval()
    {
        var owner = await UserAsync("protected-owner", Roles.Owner);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var role = await RoleAsync(scope, Roles.Owner);
        var service = scope.ServiceProvider.GetRequiredService<IAccessService>();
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
    public async Task SharedMappingEditShouldInvalidateAllAssignedUsersAcrossPropertiesButNotUnrelatedUsers()
    {
        var owner = await UserAsync("stamp-owner", Roles.Owner);
        var first = await UserAsync("stamp-first");
        var second = await UserAsync("stamp-second");
        var unrelated = await UserAsync("stamp-unrelated");
        var a = await PropertyAsync("STAMP-A");
        var b = await PropertyAsync("STAMP-B");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IAccessService>();
        var manager = await RoleAsync(scope, Roles.Manager);
        var cashier = await RoleAsync(scope, Roles.CashierAccountant);
        foreach (
            var assignment in new[]
            {
                (first, a, manager.Id),
                (second, b, manager.Id),
                (unrelated, a, cashier.Id),
            }
        )
        {
            (
                await service.SetUserAccessAsync(
                    owner,
                    assignment.Item1,
                    await service.GetAccessVersionAsync(assignment.Item1),
                    false,
                    [new(assignment.Item2, assignment.Item3, [])]
                )
            ).ShouldSucceed();
        }
        var before = await service.GetAccessVersionAsync(unrelated);
        var secondBefore = await service.GetAccessVersionAsync(second);
        using var login = await FunctionalTestSetup.Client.PostAsJsonAsync(
            "/api/v1/users/login",
            new { Email = "stamp-first@local", Password }
        );
        var tokens = await login.Content.ReadFromJsonAsync<AccessTokenResponse>();
        tokens.ShouldNotBeNull();
        var edited = (
            await service.UpdateRoleAsync(
                owner,
                manager.Id,
                manager.AccessVersion,
                [Capabilities.PropertyRead],
                true
            )
        ).ShouldSucceed();
        edited.Capabilities.ShouldBe([Capabilities.PropertyRead]);
        (await service.GetAccessVersionAsync(second)).ShouldNotBe(secondBefore);
        (await service.GetAccessVersionAsync(unrelated)).ShouldBe(before);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/users/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
        using var response = await FunctionalTestSetup.Client.SendAsync(request);
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        await scope
            .ServiceProvider.GetRequiredService<ApplicationDbContextInitialiser>()
            .TrySeedAsync();
        (
            (await service.GetPropertyAccessAsync(first, a)).ShouldSucceed()
        ).RoleCapabilities.ShouldBe([Capabilities.PropertyRead]);
        (
            await service.UpdateRoleAsync(owner, manager.Id, edited.Version, [], true)
        ).Error.Kind.ShouldBe(ApplicationErrorKind.Validation);
    }

    [Test]
    public async Task ConcurrentOwnerDemotionsShouldKeepOneProtectedOwner()
    {
        var first = await UserAsync("owner-race-first", Roles.Owner);
        var second = await UserAsync("owner-race-second", Roles.Owner);
        var p = await PropertyAsync("OWNER-RACE");
        using var firstScope = FunctionalTestSetup.ScopeFactory.CreateScope();
        using var secondScope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var a = firstScope.ServiceProvider.GetRequiredService<IAccessService>();
        var b = secondScope.ServiceProvider.GetRequiredService<IAccessService>();
        var manager = await RoleAsync(firstScope, Roles.Manager);
        async Task<bool> Demote(IAccessService service, Guid actor, Guid target)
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
        var service = verify.ServiceProvider.GetRequiredService<IAccessService>();
        new[]
        {
            await service.HasGlobalPropertyAccessAsync(first),
            await service.HasGlobalPropertyAccessAsync(second),
        }
            .Count(value => value)
            .ShouldBe(1);
    }

    [Test]
    public async Task StaleAccessAndRoleRevisionsShouldFailWithoutOverwritingChanges()
    {
        var owner = await UserAsync("revision-owner", Roles.Owner);
        var staff = await UserAsync("revision-staff");
        var p = await PropertyAsync("REVISION");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IAccessService>();
        var role = (
            await service.CreatePropertyRoleAsync(owner, p, "Reader", [Capabilities.PropertyRead])
        ).ShouldSucceed();
        var before = await service.GetAccessVersionAsync(staff);
        (
            await service.SetUserAccessAsync(owner, staff, before, false, [new(p, role.Id, [])])
        ).ShouldSucceed();
        (
            await service.SetMemberAccessAsync(owner, p, staff, before, role.Id, [])
        ).Error.Kind.ShouldBe(ApplicationErrorKind.Concurrency);
        (
            await service.UpdateRoleAsync(
                owner,
                role.Id,
                role.Version,
                [Capabilities.PropertyRead, Capabilities.AuditRead],
                true
            )
        ).ShouldSucceed();
        (
            await service.UpdateRoleAsync(
                owner,
                role.Id,
                role.Version,
                [Capabilities.PropertyRead],
                true
            )
        ).Error.Kind.ShouldBe(ApplicationErrorKind.Concurrency);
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
