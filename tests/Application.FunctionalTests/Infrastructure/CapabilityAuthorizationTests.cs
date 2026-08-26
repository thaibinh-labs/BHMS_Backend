using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Application.FunctionalTests.Infrastructure;

public class CapabilityAuthorizationTests : TestBase
{
    private const string ValidPassword = "CapabilityTesting1234!";

    [Test]
    public async Task DefaultProfilesAndCustomRoleShouldResolveMultiRoleCapabilityUnion()
    {
        await SeedAccessModelAsync();
        var ownerId = await CreateUserAsync("union-owner@local", Roles.Owner);
        var targetUserId = await CreateUserAsync("union-user@local");

        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var accessService = scope.ServiceProvider.GetRequiredService<IAccessService>();
        var managerRoleId = await GetRoleIdAsync(scope, Roles.Manager);
        var createCustomRole = await accessService.CreateRoleAsync(
            ownerId,
            "FrontDeskOperator",
            [Capabilities.PropertyRead, Capabilities.PaymentCorrect]);

        createCustomRole.Result.Succeeded.ShouldBeTrue();
        (await accessService.SetUserRolesAsync(
            ownerId,
            targetUserId,
            [managerRoleId, createCustomRole.RoleId])).Succeeded.ShouldBeTrue();

        var capabilities = await accessService.GetCapabilitiesAsync(targetUserId);
        capabilities.ShouldBe(
            CapabilityCatalog.DefaultRoleMappings[Roles.Manager]
                .Append(Capabilities.PaymentCorrect)
                .ToHashSet(StringComparer.Ordinal),
            ignoreOrder: true);
        capabilities.ShouldNotContain(Capabilities.AccessRolesManage);
        (await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .UserRoles.CountAsync(assignment =>
                assignment.UserId == targetUserId && assignment.IsActive)).ShouldBe(2);
    }

    [Test]
    public async Task UnknownCapabilityShouldBeRejectedWithoutCreatingDatabaseMetadata()
    {
        await SeedAccessModelAsync();
        var ownerId = await CreateUserAsync("catalog-owner@local", Roles.Owner);

        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var accessService = scope.ServiceProvider.GetRequiredService<IAccessService>();
        var result = await accessService.CreateRoleAsync(
            ownerId,
            "UnknownCapabilityRole",
            ["unknown.capability"]);
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        result.Result.Succeeded.ShouldBeFalse();
        result.Result.Errors.ShouldContain(AccessService.UnknownCapabilityError);
        (await context.PermissionDefinitions
            .AnyAsync(permission => permission.Key == "unknown.capability")).ShouldBeFalse();
        (await context.Roles
            .AnyAsync(role => role.Name == "UnknownCapabilityRole")).ShouldBeFalse();
    }

    [Test]
    public async Task ProtectedOwnerShouldRejectRenameAndCriticalCapabilityRemoval()
    {
        await SeedAccessModelAsync();
        var ownerId = await CreateUserAsync("protected-owner@local", Roles.Owner);

        var withoutRoleManagement = CapabilityCatalog.DefaultRoleMappings[Roles.Owner]
            .Where(capability => capability != Capabilities.AccessRolesManage)
            .ToArray();
        using (var mappingScope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var ownerRole = await mappingScope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>()
                .Roles.SingleAsync(role => role.Name == Roles.Owner);
            var accessService = mappingScope.ServiceProvider.GetRequiredService<IAccessService>();
            var mappingResult = await accessService.SetRoleCapabilitiesAsync(
                ownerId,
                ownerRole.Id,
                withoutRoleManagement);
            mappingResult.Succeeded.ShouldBeFalse();
        }

        using (var deleteScope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var roleManager = deleteScope.ServiceProvider
                .GetRequiredService<RoleManager<ApplicationRole>>();
            var ownerRole = await roleManager.FindByNameAsync(Roles.Owner);
            ownerRole.ShouldNotBeNull();
            await Should.ThrowAsync<InvalidOperationException>(() =>
                roleManager.DeleteAsync(ownerRole));
        }

        using (var persistenceScope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var context = persistenceScope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();
            var ownerRoleId = await context.Roles
                .Where(role => role.Name == Roles.Owner)
                .Select(role => role.Id)
                .SingleAsync();
            var criticalMapping = await context.RolePermissions.SingleAsync(mapping =>
                mapping.RoleId == ownerRoleId
                && mapping.PermissionKey == Capabilities.AccessUsersManage);
            criticalMapping.IsActive = false;
            await Should.ThrowAsync<InvalidOperationException>(() => context.SaveChangesAsync());
        }

        using (var renameScope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var roleManager = renameScope.ServiceProvider
                .GetRequiredService<RoleManager<ApplicationRole>>();
            var ownerRole = await roleManager.FindByNameAsync(Roles.Owner);
            ownerRole.ShouldNotBeNull();
            ownerRole.Name = "RenamedOwner";
            var renameResult = await roleManager.UpdateAsync(ownerRole);
            renameResult.Succeeded.ShouldBeFalse();
            renameResult.Errors.Select(error => error.Code)
                .ShouldContain("ProtectedOwnerInvariant");
        }
    }

    [Test]
    public async Task ConcurrentRoleChangesShouldKeepOneActiveProtectedOwner()
    {
        await SeedAccessModelAsync();
        var firstOwnerId = await CreateUserAsync("access-owner-1@local", Roles.Owner);
        var secondOwnerId = await CreateUserAsync("access-owner-2@local", Roles.Owner);
        var administratorId = await CreateUserAsync("access-admin@local");

        string managerRoleId;
        string administratorRoleId;
        using (var setupScope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var accessService = setupScope.ServiceProvider.GetRequiredService<IAccessService>();
            managerRoleId = await GetRoleIdAsync(setupScope, Roles.Manager);
            var administratorCapabilities = CapabilityCatalog.DefaultRoleMappings[Roles.Manager]
                .Append(Capabilities.AccessUsersManage)
                .ToArray();
            var createRole = await accessService.CreateRoleAsync(
                firstOwnerId,
                "AccessAdministrator",
                administratorCapabilities);
            createRole.Result.Succeeded.ShouldBeTrue();
            administratorRoleId = createRole.RoleId;
            (await accessService.SetUserRolesAsync(
                firstOwnerId,
                administratorId,
                [administratorRoleId])).Succeeded.ShouldBeTrue();
        }

        using var firstScope = FunctionalTestSetup.ScopeFactory.CreateScope();
        using var secondScope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var firstService = firstScope.ServiceProvider.GetRequiredService<IAccessService>();
        var secondService = secondScope.ServiceProvider.GetRequiredService<IAccessService>();
        var results = await Task.WhenAll(
            firstService.SetUserRolesAsync(administratorId, firstOwnerId, [managerRoleId]),
            secondService.SetUserRolesAsync(administratorId, secondOwnerId, [managerRoleId]));

        using var verificationScope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = verificationScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var activeOwnerCount = await (
            from user in context.Users
            join assignment in context.UserRoles on user.Id equals assignment.UserId
            join role in context.Roles on assignment.RoleId equals role.Id
            where user.IsActive
                && assignment.IsActive
                && role.IsActive
                && role.IsProtected
            select user.Id)
            .Distinct()
            .CountAsync();

        results.Count(result => result.Succeeded).ShouldBe(1);
        results.Count(result => !result.Succeeded).ShouldBe(1);
        activeOwnerCount.ShouldBe(1);
    }

    [Test]
    public async Task RolePermissionChangeShouldInvalidateExistingBearerAccess()
    {
        await SeedAccessModelAsync();
        var ownerId = await CreateUserAsync("stamp-owner@local", Roles.Owner);
        await CreateUserAsync("stamp-manager@local", Roles.Manager);

        using var loginResponse = await FunctionalTestSetup.Client.PostAsJsonAsync(
            "/api/Users/login",
            new { Email = "stamp-manager@local", Password = ValidPassword });
        var tokens = await loginResponse.Content.ReadFromJsonAsync<AccessTokenResponse>();
        loginResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        tokens.ShouldNotBeNull();

        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var managerRole = await scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>()
                .Roles.SingleAsync(role => role.Name == Roles.Manager);
            var updatedCapabilities = CapabilityCatalog.DefaultRoleMappings[Roles.Manager]
                .Where(capability => capability != Capabilities.PropertyManage)
                .ToArray();
            var accessService = scope.ServiceProvider.GetRequiredService<IAccessService>();
            (await accessService.SetRoleCapabilitiesAsync(
                ownerId,
                managerRole.Id,
                updatedCapabilities)).Succeeded.ShouldBeTrue();
        }

        using var logoutRequest = new HttpRequestMessage(HttpMethod.Post, "/api/Users/logout")
        {
            Content = JsonContent.Create(new { }),
        };
        logoutRequest.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            tokens.AccessToken);
        using var response = await FunctionalTestSetup.Client.SendAsync(logoutRequest);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private static async Task SeedAccessModelAsync()
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        await scope.ServiceProvider
            .GetRequiredService<ApplicationDbContextInitialiser>()
            .TrySeedAsync();
    }

    private static async Task<string> CreateUserAsync(string email, params string[] roles)
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            IsActive = true,
        };
        (await userManager.CreateAsync(user, ValidPassword)).Succeeded.ShouldBeTrue();
        if (roles.Length > 0)
        {
            (await userManager.AddToRolesAsync(user, roles)).Succeeded.ShouldBeTrue();
        }

        return user.Id;
    }

    private static async Task<string> GetRoleIdAsync(IServiceScope scope, string roleName)
    {
        return await scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>()
            .Roles
            .Where(role => role.Name == roleName)
            .Select(role => role.Id)
            .SingleAsync();
    }
}
