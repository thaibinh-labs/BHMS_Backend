using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Application.FunctionalTests.Infrastructure;

public sealed class PropertyScopePolicyTests : TestBase
{
    private const string Password = "PropertyScopePolicy1234!";

    [Test]
    public async Task ResolverShouldUseOnlyActiveAssignmentsAndNeverExpandScopeFromMultipleRoles()
    {
        await SeedAccessModelAsync();
        var ownerId = await TestApp.RunAsUserAsync("scope-policy-owner@local", Password, [Roles.Owner]);
        var userId = await TestApp.RunAsUserAsync("scope-policy-user@local", Password, [Roles.Manager]);
        var first = await AddPropertyAsync("POLICY-1");
        var second = await AddPropertyAsync("POLICY-2");

        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByIdAsync(userId.ToString("D"));
        user.ShouldNotBeNull();
        (await userManager.AddToRoleAsync(user, Roles.CashierAccountant)).Succeeded.ShouldBeTrue();

        var accessService = scope.ServiceProvider.GetRequiredService<IAccessService>();
        var resolver = scope.ServiceProvider.GetRequiredService<IPropertyScopeResolver>();
        (await resolver.ResolveAsync(ownerId)).HasGlobalAccess.ShouldBeTrue();
        (await accessService.SetUserPropertyScopesAsync(ownerId, userId, [first.Id, second.Id]))
            .Succeeded.ShouldBeTrue();
        (await resolver.ResolveAsync(userId)).PropertyIds
            .ShouldBe(new HashSet<Guid> { first.Id, second.Id }, ignoreOrder: true);

        (await accessService.SetUserPropertyScopesAsync(ownerId, userId, [second.Id]))
            .Succeeded.ShouldBeTrue();
        (await resolver.ResolveAsync(userId)).PropertyIds
            .ShouldBe(new HashSet<Guid> { second.Id });

        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var rows = await context.UserPropertyScopes
            .Where(item => item.UserId == userId)
            .ToListAsync();
        rows.Count.ShouldBe(2);
        rows.Single(item => item.PropertyId == first.Id).IsActive.ShouldBeFalse();
        rows.Single(item => item.PropertyId == second.Id).IsActive.ShouldBeTrue();

        user.IsActive = false;
        (await userManager.UpdateAsync(user)).Succeeded.ShouldBeTrue();
        var inactiveScope = await resolver.ResolveAsync(userId);
        inactiveScope.HasGlobalAccess.ShouldBeFalse();
        inactiveScope.PropertyIds.ShouldBeEmpty();
    }

    [Test]
    public async Task AssignmentShouldRequireUsersManageAndConstrainNonGlobalActorScope()
    {
        await SeedAccessModelAsync();
        await CreateRoleAsync("RoleAdministrator", [Capabilities.AccessRolesManage]);
        await CreateRoleAsync("ScopeAdministrator", [Capabilities.AccessUsersManage]);
        var ownerId = await TestApp.RunAsUserAsync("scope-admin-owner@local", Password, [Roles.Owner]);
        var rolesOnlyId = await TestApp.RunAsUserAsync(
            "roles-only@local",
            Password,
            ["RoleAdministrator"]);
        var scopeAdminId = await TestApp.RunAsUserAsync(
            "scope-admin@local",
            Password,
            ["ScopeAdministrator"]);
        var targetId = await TestApp.RunAsUserAsync("scope-target@local", Password, [Roles.Manager]);
        var assigned = await AddPropertyAsync("ADMIN-1");
        var outside = await AddPropertyAsync("ADMIN-2");

        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IAccessService>();

        var wrongCapability = await service.SetUserPropertyScopesAsync(
            rolesOnlyId,
            targetId,
            [assigned.Id]);
        wrongCapability.ErrorCode.ShouldBe(AuditReasonCode.MissingCapability);

        (await service.SetUserPropertyScopesAsync(ownerId, scopeAdminId, [assigned.Id]))
            .Succeeded.ShouldBeTrue();
        var beyondActor = await service.SetUserPropertyScopesAsync(
            scopeAdminId,
            targetId,
            [outside.Id]);
        beyondActor.ErrorCode.ShouldBe(AuditReasonCode.GrantBeyondPropertyScope);

        (await service.SetUserPropertyScopesAsync(scopeAdminId, targetId, [assigned.Id]))
            .Succeeded.ShouldBeTrue();
        (await scope.ServiceProvider.GetRequiredService<IPropertyScopeResolver>()
            .ResolveAsync(targetId)).PropertyIds.ShouldBe(new HashSet<Guid> { assigned.Id });
    }

    [Test]
    public async Task AssignmentShouldHideMissingPropertiesAndRejectProtectedOwnerRows()
    {
        await SeedAccessModelAsync();
        var ownerId = await TestApp.RunAsUserAsync("scope-owner-a@local", Password, [Roles.Owner]);
        var otherOwnerId = await TestApp.RunAsUserAsync("scope-owner-b@local", Password, [Roles.Owner]);
        var managerId = await TestApp.RunAsUserAsync("scope-missing-target@local", Password, [Roles.Manager]);
        var property = await AddPropertyAsync("OWNER-SCOPE-1");
        var missingPropertyId = Guid.CreateVersion7();

        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IAccessService>();
        var protectedOwner = await service.SetUserPropertyScopesAsync(
            ownerId,
            otherOwnerId,
            [property.Id]);
        protectedOwner.ErrorCode.ShouldBe(AuditReasonCode.ProtectedOwner);

        var missingProperty = await service.SetUserPropertyScopesAsync(
            ownerId,
            managerId,
            [missingPropertyId]);
        missingProperty.ErrorCode.ShouldBe(AuditReasonCode.TargetNotFound);

        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await context.UserPropertyScopes.AnyAsync(item => item.UserId == managerId)).ShouldBeFalse();
        var denied = await context.AuditEvents
            .Where(item => item.Action == AuditAction.SetUserPropertyScopes
                && item.Outcome == AuditOutcome.Denied)
            .ToListAsync();
        denied.Count.ShouldBe(2);
        denied.Single(item => item.ReasonCode == AuditReasonCode.TargetNotFound)
            .ChangesJson.ShouldContain(missingPropertyId.ToString("D"));
        denied.All(item => !item.ChangesJson.Contains("OWNER-SCOPE-1", StringComparison.Ordinal))
            .ShouldBeTrue();
    }

    [Test]
    public async Task ScopeStorageShouldEnforceCompositeIdentityAndRestrictiveForeignKeys()
    {
        await SeedAccessModelAsync();
        var ownerId = await TestApp.RunAsUserAsync("scope-storage-owner@local", Password, [Roles.Owner]);
        var managerId = await TestApp.RunAsUserAsync("scope-storage-user@local", Password, [Roles.Manager]);
        var property = await AddPropertyAsync("SCOPE-STORAGE-1");
        var now = DateTimeOffset.UtcNow;

        using (var setup = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var context = setup.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            context.UserPropertyScopes.Add(new UserPropertyScope(managerId, property.Id, ownerId, now));
            await context.SaveChangesAsync();
        }

        using (var duplicate = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var context = duplicate.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            context.UserPropertyScopes.Add(new UserPropertyScope(managerId, property.Id, ownerId, now));
            await Should.ThrowAsync<DbUpdateException>(() => context.SaveChangesAsync());
        }

        using (var invalidForeignKey = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var context = invalidForeignKey.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            context.UserPropertyScopes.Add(new UserPropertyScope(
                managerId,
                Guid.CreateVersion7(),
                ownerId,
                now));
            await Should.ThrowAsync<DbUpdateException>(() => context.SaveChangesAsync());
        }

        using var deletion = FunctionalTestSetup.ScopeFactory.CreateScope();
        var deleteContext = deletion.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var assignedProperty = await deleteContext.Properties.SingleAsync(item => item.Id == property.Id);
        deleteContext.Properties.Remove(assignedProperty);
        await Should.ThrowAsync<DbUpdateException>(() => deleteContext.SaveChangesAsync());
    }

    private static async Task SeedAccessModelAsync()
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ApplicationDbContextInitialiser>().TrySeedAsync();
    }

    private static async Task CreateRoleAsync(string name, IReadOnlyCollection<string> capabilities)
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();
        var role = new ApplicationRole { Name = name, IsActive = true };
        (await roleManager.CreateAsync(role)).Succeeded.ShouldBeTrue();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        context.RolePermissions.AddRange(capabilities.Select(capability => new RolePermission
        {
            RoleId = role.Id,
            PermissionKey = capability,
            IsActive = true,
        }));
        await context.SaveChangesAsync();
    }

    private static async Task<Property> AddPropertyAsync(string code)
    {
        var property = Property.Create(code, code);
        await TestApp.AddAsync(property);
        return property;
    }
}
