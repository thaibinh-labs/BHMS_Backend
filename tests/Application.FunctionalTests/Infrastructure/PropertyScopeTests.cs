using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Application.FunctionalTests.Infrastructure;

public sealed class PropertyScopeTests : TestBase
{
    [Test]
    public async Task OwnerIsGlobalAndOtherUsersResolveOnlyActiveAssignedProperties()
    {
        await SeedAccessModelAsync();
        var ownerId = await TestApp.RunAsOwnerAsync();
        var userId = await TestApp.RunAsUserAsync("scoped-user@local", "ScopeTesting1234!", [Roles.Manager]);
        var first = Property.Create("SCOPE-1", "Scope One");
        var second = Property.Create("SCOPE-2", "Scope Two");
        await TestApp.AddAsync(first);
        await TestApp.AddAsync(second);

        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IAccessService>();
        var resolver = scope.ServiceProvider.GetRequiredService<IPropertyScopeResolver>();
        (await resolver.ResolveAsync(ownerId)).HasGlobalAccess.ShouldBeTrue();
        (await service.SetUserPropertyScopesAsync(ownerId, userId, [first.Id, second.Id])).Succeeded.ShouldBeTrue();
        (await resolver.ResolveAsync(userId)).PropertyIds.ShouldBe(new HashSet<Guid> { first.Id, second.Id }, ignoreOrder: true);

        var rows = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .UserPropertyScopes.Where(row => row.UserId == userId).ToListAsync();
        rows.Count.ShouldBe(2);
        rows.All(row => row.IsActive).ShouldBeTrue();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var stampBefore = await userManager.FindByIdAsync(userId.ToString("D"));
        var originalStamp = stampBefore!.SecurityStamp;
        (await service.SetUserPropertyScopesAsync(ownerId, userId, [second.Id])).Succeeded.ShouldBeTrue();
        var stampAfter = await userManager.FindByIdAsync(userId.ToString("D"));
        stampAfter!.SecurityStamp.ShouldNotBe(originalStamp);
        rows = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .UserPropertyScopes.Where(row => row.UserId == userId).ToListAsync();
        rows.Single(row => row.PropertyId == first.Id).IsActive.ShouldBeFalse();
        rows.Single(row => row.PropertyId == second.Id).IsActive.ShouldBeTrue();
        (await resolver.ResolveAsync(userId)).PropertyIds.ShouldBe(new HashSet<Guid> { second.Id }, ignoreOrder: true);

        var audit = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .AuditEvents.Where(item => item.Action == AuditAction.SetUserPropertyScopes).ToListAsync();
        audit.Count.ShouldBe(2);
        audit.All(item => item.Outcome == AuditOutcome.Succeeded).ShouldBeTrue();
        audit.All(item => item.ChangesJson.Contains("PropertyIds", StringComparison.Ordinal)).ShouldBeTrue();
    }

    [Test]
    public async Task ScopeAssignmentDeniesSelfOutOfScopeInactiveAndProtectedOwnerAssignments()
    {
        await SeedAccessModelAsync();
        var ownerId = await TestApp.RunAsOwnerAsync();
        var userId = await TestApp.RunAsUserAsync("scoped-target@local", "ScopeTesting1234!", [Roles.Manager]);
        var otherId = await TestApp.RunAsUserAsync("scoped-owner@local", "ScopeTesting1234!", [Roles.Owner]);
        var property = Property.Create("DENY-1", "Denied Property");
        await TestApp.AddAsync(property);

        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        context.UserPropertyScopes.Add(new UserPropertyScope
        {
            UserId = userId, PropertyId = property.Id, IsActive = true,
            AssignedAtUtc = DateTimeOffset.UtcNow, AssignedByUserId = ownerId,
        });
        await context.SaveChangesAsync();
        var service = scope.ServiceProvider.GetRequiredService<IAccessService>();

        var self = await service.SetUserPropertyScopesAsync(userId, userId, []);
        self.ErrorCode.ShouldBe(AuditReasonCode.SelfAssignment);
        var owner = await service.SetUserPropertyScopesAsync(ownerId, otherId, [property.Id]);
        owner.ErrorCode.ShouldBe(AuditReasonCode.ProtectedOwner);
        var unknown = await service.SetUserPropertyScopesAsync(ownerId, userId, [Guid.CreateVersion7()]);
        unknown.ErrorCode.ShouldBe(AuditReasonCode.TargetNotFound);
        (await context.UserPropertyScopes.CountAsync(row => row.UserId == userId && row.IsActive)).ShouldBe(1);
        (await context.AuditEvents.CountAsync(item => item.Outcome == AuditOutcome.Denied)).ShouldBe(3);
        (await context.AuditEvents.Where(item => item.Outcome == AuditOutcome.Denied)
            .AllAsync(item => item.ChangesJson == "[]")).ShouldBeTrue();
    }

    [Test]
    public async Task NonGlobalActorCannotAssignOutsideOwnScopeAndInactivePropertiesAreRejected()
    {
        await SeedAccessModelAsync();
        var actorId = await TestApp.RunAsUserAsync("scope-manager@local", "ScopeTesting1234!", []);
        var targetId = await TestApp.RunAsUserAsync("scope-target-2@local", "ScopeTesting1234!", [Roles.Manager]);
        var assigned = Property.Create("ACTOR-1", "Actor Property");
        var outside = Property.Create("ACTOR-2", "Outside Property");
        var inactive = Property.Create("ACTOR-3", "Inactive Property");
        await TestApp.AddAsync(assigned);
        await TestApp.AddAsync(outside);
        await TestApp.AddAsync(inactive);

        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var accessRole = new ApplicationRole { Name = "ScopeAdministrator", IsActive = true };
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();
        (await roleManager.CreateAsync(accessRole)).Succeeded.ShouldBeTrue();
        context.RolePermissions.Add(new RolePermission
        {
            RoleId = accessRole.Id, PermissionKey = Capabilities.AccessUsersManage, IsActive = true,
        });
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var actor = await userManager.FindByIdAsync(actorId.ToString("D"));
        (await userManager.AddToRoleAsync(actor!, Roles.Manager)).Succeeded.ShouldBeTrue();
        (await userManager.AddToRoleAsync(actor!, accessRole.Name!)).Succeeded.ShouldBeTrue();
        context.UserPropertyScopes.Add(new UserPropertyScope
        {
            UserId = actorId, PropertyId = assigned.Id, IsActive = true,
            AssignedAtUtc = DateTimeOffset.UtcNow, AssignedByUserId = actorId,
        });
        context.UserPropertyScopes.Add(new UserPropertyScope
        {
            UserId = actorId, PropertyId = inactive.Id, IsActive = true,
            AssignedAtUtc = DateTimeOffset.UtcNow, AssignedByUserId = actorId,
        });
        // Property lifecycle is a later checkpoint; emulate persisted inactive state for the assignment guard.
        await context.SaveChangesAsync();
        await context.Database.ExecuteSqlInterpolatedAsync($"UPDATE \"Properties\" SET \"Status\" = 'inactive' WHERE \"Id\" = {inactive.Id}");
        context.ChangeTracker.Clear();

        var service = scope.ServiceProvider.GetRequiredService<IAccessService>();
        (await scope.ServiceProvider.GetRequiredService<IPropertyScopeResolver>().ResolveAsync(actorId))
            .PropertyIds.ShouldBe(new HashSet<Guid> { assigned.Id, inactive.Id }, ignoreOrder: true);
        var outsideResult = await service.SetUserPropertyScopesAsync(actorId, targetId, [outside.Id]);
        outsideResult.ErrorCode.ShouldBe(AuditReasonCode.PropertyScopeBeyondActor);
        var inactiveResult = await service.SetUserPropertyScopesAsync(actorId, targetId, [inactive.Id]);
        inactiveResult.ErrorCode.ShouldBe(AuditReasonCode.InactiveProperty);
        (await context.UserPropertyScopes.CountAsync(row => row.UserId == targetId)).ShouldBe(0);
    }

    [Test]
    public async Task AssignmentEndpointRotatesStampAndRejectsExistingBearerToken()
    {
        await SeedAccessModelAsync();
        await TestApp.RunAsUserAsync("scope-api-owner@local", "OwnerTesting1234!", [Roles.Owner]);
        var targetId = await TestApp.RunAsUserAsync("scope-api-target@local", "ScopeTesting1234!", [Roles.Manager]);
        var property = Property.Create("API-SCOPE-1", "API Scope Property");
        await TestApp.AddAsync(property);

        using var login = await FunctionalTestSetup.Client.PostAsJsonAsync("/api/Users/login",
            new { Email = "scope-api-target@local", Password = "ScopeTesting1234!" });
        login.StatusCode.ShouldBe(HttpStatusCode.OK);
        var tokens = await login.Content.ReadFromJsonAsync<AccessTokenResponse>();
        tokens.ShouldNotBeNull();
        using var ownerLogin = await FunctionalTestSetup.Client.PostAsJsonAsync("/api/Users/login",
            new { Email = "scope-api-owner@local", Password = "OwnerTesting1234!" });
        var ownerTokens = await ownerLogin.Content.ReadFromJsonAsync<AccessTokenResponse>();
        ownerTokens.ShouldNotBeNull();

        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var target = await userManager.FindByIdAsync(targetId.ToString("D"));
        var originalStamp = target!.SecurityStamp;
        using var request = new HttpRequestMessage(HttpMethod.Put,
            $"/api/v1/users/{targetId:D}/property-scope")
        {
            Content = JsonContent.Create(new { PropertyIds = new[] { property.Id } }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ownerTokens.AccessToken);
        using var updated = await FunctionalTestSetup.Client.SendAsync(request);
        updated.StatusCode.ShouldBe(HttpStatusCode.NoContent, await updated.Content.ReadAsStringAsync());
        (await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users.AsNoTracking()
            .Where(user => user.Id == targetId).Select(user => user.SecurityStamp).SingleAsync())
            .ShouldNotBe(originalStamp);

        using var me = new HttpRequestMessage(HttpMethod.Get, "/api/Users/me");
        me.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
        using var rejected = await FunctionalTestSetup.Client.SendAsync(me);
        rejected.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task AuditFailureRollsBackScopeAndSecurityStamp()
    {
        await SeedAccessModelAsync();
        var ownerId = await TestApp.RunAsOwnerAsync();
        var targetId = await TestApp.RunAsUserAsync("scope-rollback@local", "ScopeTesting1234!", [Roles.Manager]);
        var original = Property.Create("ROLLBACK-1", "Original Scope");
        var replacement = Property.Create("ROLLBACK-2", "Replacement Scope");
        await TestApp.AddAsync(original);
        await TestApp.AddAsync(replacement);
        using (var setup = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            (await setup.ServiceProvider.GetRequiredService<IAccessService>()
                .SetUserPropertyScopesAsync(ownerId, targetId, [original.Id])).Succeeded.ShouldBeTrue();
        }

        string originalStamp;
        using (var setup = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var context = setup.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            originalStamp = await context.Users.AsNoTracking().Where(user => user.Id == targetId)
                .Select(user => user.SecurityStamp).SingleAsync() ?? string.Empty;
            var service = new AccessService(context,
                setup.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>(),
                setup.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(),
                new RejectingAuditService(),
                setup.ServiceProvider.GetRequiredService<IPropertyScopeResolver>());
            await Should.ThrowAsync<InvalidOperationException>(() =>
                service.SetUserPropertyScopesAsync(ownerId, targetId, [replacement.Id]));
        }

        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var verifyContext = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await verifyContext.UserPropertyScopes.Where(row => row.UserId == targetId && row.IsActive)
            .Select(row => row.PropertyId).SingleAsync()).ShouldBe(original.Id);
        (await verifyContext.Users.AsNoTracking().Where(user => user.Id == targetId)
            .Select(user => user.SecurityStamp).SingleAsync()).ShouldBe(originalStamp);
    }

    private static async Task SeedAccessModelAsync()
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ApplicationDbContextInitialiser>().TrySeedAsync();
    }

    private sealed class RejectingAuditService : IAuditService
    {
        public void StageSucceeded(AuditEventDraft auditEvent) =>
            throw new InvalidOperationException("Forced audit staging failure.");

        public Task WriteDeniedAsync(AuditEventDraft auditEvent, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}
