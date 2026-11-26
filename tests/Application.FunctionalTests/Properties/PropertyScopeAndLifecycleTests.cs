using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.FunctionalTests.Access;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace BHMS_Backend.Application.FunctionalTests.Properties;

public sealed class PropertyScopeAndLifecycleTests : TestBase
{
    private const string ValidPassword = "PropertyScopeTesting1234!";

    [Test]
    public async Task ScopeAssignmentShouldPersistResolveAndInvalidateExistingBearer()
    {
        var owner = await CreateUserAsync("scope-owner@local", Roles.Owner);
        var manager = await CreateUserAsync("scope-manager@local", Roles.Manager);
        var propertyId = await CreatePropertyAsync("SCOPE-1");
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<
                UserManager<ApplicationUser>
            >();
            var currentManager = await userManager.FindByIdAsync(manager.Id.ToString("D"));
            currentManager.ShouldNotBeNull();
            (
                await userManager.AddToRoleAsync(currentManager, Roles.CashierAccountant)
            ).Succeeded.ShouldBeTrue();
            var beforeAssignment = await scope
                .ServiceProvider.GetRequiredService<IPropertyScopeResolver>()
                .ResolveAsync(manager.Id);
            beforeAssignment.HasGlobalAccess.ShouldBeFalse();
            beforeAssignment.PropertyIds.ShouldBeEmpty();
        }
        var managerToken = await IssueAccessTokenAsync(manager);
        var ownerToken = await IssueAccessTokenAsync(owner);

        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var access = scope.ServiceProvider.GetRequiredService<IAccessService>();
            (
                await access.AssignTestPropertyScopesAsync(owner.Id, manager.Id, [propertyId])
            ).IsSuccess.ShouldBeTrue();
            var resolved = await scope
                .ServiceProvider.GetRequiredService<IPropertyScopeResolver>()
                .ResolveAsync(manager.Id);
            resolved.HasGlobalAccess.ShouldBeFalse();
            resolved.PropertyIds.ShouldBe(new HashSet<Guid> { propertyId });

            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            (await context.UserPropertyScopes.CountAsync()).ShouldBe(1);
            var row = await context.UserPropertyScopes.SingleAsync();
            row.CreatedByUserId.ShouldBe(owner.Id);
            row.IsActive.ShouldBeTrue();
            var ownerScope = await scope
                .ServiceProvider.GetRequiredService<IPropertyScopeResolver>()
                .ResolveAsync(owner.Id);
            ownerScope.HasGlobalAccess.ShouldBeTrue();
        }

        using var assignRequest = Authorized(
            HttpMethod.Put,
            $"/api/v1/users/{manager.Id:D}/property-scope",
            ownerToken
        );
        assignRequest.Content = JsonContent.Create(new { PropertyIds = new[] { propertyId } });
        using var assignResponse = await FunctionalTestSetup.Client.SendAsync(assignRequest);
        assignResponse.StatusCode.ShouldBe(HttpStatusCode.NotFound);

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/Users/logout")
        {
            Content = JsonContent.Create(new { }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", managerToken);
        using var response = await FunctionalTestSetup.Client.SendAsync(request);
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task AssignmentShouldRejectSelfChangeAndInactivePropertyWithoutChangingExistingScope()
    {
        var owner = await CreateUserAsync("scope-check-owner@local", Roles.Owner);
        var manager = await CreateUserAsync("scope-check-manager@local", Roles.Manager);
        var firstPropertyId = await CreatePropertyAsync("SCOPE-2");
        var secondPropertyId = await CreatePropertyAsync("SCOPE-3");
        var thirdPropertyId = await CreatePropertyAsync("SCOPE-4");

        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IAccessService>();
        (
            await service.AssignTestPropertyScopesAsync(owner.Id, manager.Id, [firstPropertyId])
        ).IsSuccess.ShouldBeTrue();

        var selfChange = await service.AssignTestPropertyScopesAsync(owner.Id, owner.Id, []);
        selfChange.IsSuccess.ShouldBeFalse();
        selfChange.Error.DenialReasonCode.ShouldBe(AuditReasonCode.SelfAssignment);

        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var property = await context.Properties.SingleAsync(candidate =>
            candidate.Id == secondPropertyId
        );
        property.Deactivate();
        await context.SaveChangesAsync();
        var inactiveReassignment = await service.AssignTestPropertyScopesAsync(
            owner.Id,
            manager.Id,
            [firstPropertyId, secondPropertyId]
        );
        inactiveReassignment.IsSuccess.ShouldBeFalse();
        (await context.UserPropertyScopes.CountAsync()).ShouldBe(1);
        var retainedScope = await context.UserPropertyScopes.SingleAsync();
        retainedScope.PropertyId.ShouldBe(firstPropertyId);
        retainedScope.IsActive.ShouldBeTrue();

        (
            await service.AssignTestPropertyScopesAsync(
                owner.Id,
                manager.Id,
                [firstPropertyId, thirdPropertyId]
            )
        ).IsSuccess.ShouldBeTrue();
        (
            await service.AssignTestPropertyScopesAsync(owner.Id, manager.Id, [firstPropertyId])
        ).IsSuccess.ShouldBeTrue();
        var scopeRows = await context
            .UserPropertyScopes.OrderBy(row => row.PropertyId)
            .ToListAsync();
        scopeRows.Count.ShouldBe(2);
        scopeRows.Single(row => row.PropertyId == thirdPropertyId).IsActive.ShouldBeFalse();

        (
            await service.AssignTestPropertyScopesAsync(
                owner.Id,
                manager.Id,
                [firstPropertyId, thirdPropertyId]
            )
        ).IsSuccess.ShouldBeTrue();
        scopeRows = await context.UserPropertyScopes.OrderBy(row => row.PropertyId).ToListAsync();
        scopeRows.Count.ShouldBe(2);
        scopeRows.Single(row => row.PropertyId == thirdPropertyId).IsActive.ShouldBeTrue();

        var deniedAudit = await context.AuditEvents.SingleAsync(auditEvent =>
            auditEvent.Action == "access.user.replace"
            && auditEvent.Outcome == AuditOutcome.Denied
            && auditEvent.ReasonCode == AuditReasonCode.InvalidAssignment
        );
        deniedAudit.ChangesJson.ShouldBe("[]");
        deniedAudit.ChangesJson.ShouldNotContain("SCOPE-3");
    }

    [Test]
    public async Task ScopeChangeAndAuditShouldRollbackTogether()
    {
        var owner = await CreateUserAsync("scope-rollback-owner@local", Roles.Owner);
        var manager = await CreateUserAsync("scope-rollback-manager@local", Roles.Manager);
        var propertyId = await CreatePropertyAsync("SCOPE-ROLLBACK");
        var originalStamp = manager.SecurityStamp;

        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var services = scope.ServiceProvider;
            var service = new AccessService(
                services.GetRequiredService<ApplicationDbContext>(),
                services.GetRequiredService<RoleManager<ApplicationRole>>(),
                services.GetRequiredService<UserManager<ApplicationUser>>(),
                new RejectingAuditService(),
                services.GetRequiredService<TimeProvider>(),
                services.GetRequiredService<IHostEnvironment>(),
                services.GetRequiredService<IDatabaseExceptionClassifier>(),
                new MutationExecutor(
                    services.GetRequiredService<ApplicationDbContext>(),
                    services.GetRequiredService<IDatabaseExceptionClassifier>(),
                    new RejectingAuditService()
                )
            );
            await Should.ThrowAsync<InvalidOperationException>(() =>
                service.AssignTestPropertyScopesAsync(owner.Id, manager.Id, [propertyId])
            );
        }

        using var verification = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = verification.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (
            await context.UserPropertyScopes.AnyAsync(row => row.UserId == manager.Id)
        ).ShouldBeFalse();
        (
            await context
                .Users.Where(user => user.Id == manager.Id)
                .Select(user => user.SecurityStamp)
                .SingleAsync()
        ).ShouldBe(originalStamp);
        (
            await context.AuditEvents.AnyAsync(auditEvent =>
                auditEvent.Action == "access.user.replace"
            )
        ).ShouldBeFalse();
    }

    [Test]
    public async Task PropertyReadsAndUpdatesShouldApplyScopeBeforeCountAndHideOutOfScopeDetail()
    {
        var owner = await CreateUserAsync("read-owner@local", Roles.Owner);
        var manager = await CreateUserAsync("read-manager@local", Roles.Manager);
        var assignedPropertyId = await CreatePropertyAsync("READ-1");
        var outsidePropertyId = await CreatePropertyAsync("READ-2");
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            (
                await scope
                    .ServiceProvider.GetRequiredService<IAccessService>()
                    .AssignTestPropertyScopesAsync(owner.Id, manager.Id, [assignedPropertyId])
            ).IsSuccess.ShouldBeTrue();
        }
        var managerToken = await IssueAccessTokenAsync(manager);

        using var listRequest = Authorized(
            HttpMethod.Get,
            "/api/v1/properties?page=1&pageSize=1",
            managerToken
        );
        using var listResponse = await FunctionalTestSetup.Client.SendAsync(listRequest);
        using var listJson = JsonDocument.Parse(await listResponse.Content.ReadAsStringAsync());
        listResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        listJson.RootElement.GetProperty("totalCount").GetInt32().ShouldBe(1);
        listJson.RootElement.GetProperty("items").GetArrayLength().ShouldBe(1);
        listJson
            .RootElement.GetProperty("items")[0]
            .GetProperty("id")
            .GetGuid()
            .ShouldBe(assignedPropertyId);

        using var hiddenRequest = Authorized(
            HttpMethod.Get,
            $"/api/v1/properties/{outsidePropertyId:D}",
            managerToken
        );
        using var hiddenResponse = await FunctionalTestSetup.Client.SendAsync(hiddenRequest);
        using var missingRequest = Authorized(
            HttpMethod.Get,
            $"/api/v1/properties/{Guid.NewGuid():D}",
            managerToken
        );
        using var missingResponse = await FunctionalTestSetup.Client.SendAsync(missingRequest);
        hiddenResponse.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        missingResponse.StatusCode.ShouldBe(HttpStatusCode.NotFound);

        uint version;
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            version = await scope
                .ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .Properties.Where(property => property.Id == assignedPropertyId)
                .Select(property => property.Version)
                .SingleAsync();
        }
        using var updateRequest = Authorized(
            HttpMethod.Put,
            $"/api/v1/properties/{assignedPropertyId:D}",
            managerToken
        );
        updateRequest.Content = JsonContent.Create(
            new
            {
                Name = "Updated name",
                Address = " Address ",
                Description = (string?)null,
                Version = version,
            }
        );
        using var updateResponse = await FunctionalTestSetup.Client.SendAsync(updateRequest);
        using var updateJson = JsonDocument.Parse(await updateResponse.Content.ReadAsStringAsync());
        updateResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        updateJson.RootElement.GetProperty("name").GetString().ShouldBe("Updated name");
        updateJson.RootElement.GetProperty("version").GetUInt32().ShouldBeGreaterThan(version);

        using var staleUpdate = Authorized(
            HttpMethod.Put,
            $"/api/v1/properties/{assignedPropertyId:D}",
            managerToken
        );
        staleUpdate.Content = JsonContent.Create(
            new
            {
                Name = "Lost update attempt",
                Address = (string?)null,
                Description = (string?)null,
                Version = version,
            }
        );
        using var staleResponse = await FunctionalTestSetup.Client.SendAsync(staleUpdate);
        using var staleProblem = JsonDocument.Parse(
            await staleResponse.Content.ReadAsStringAsync()
        );
        staleResponse.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        staleProblem.RootElement.GetProperty("code").GetString().ShouldBe("concurrency_conflict");
        staleProblem.RootElement.TryGetProperty("currentVersion", out _).ShouldBeFalse();

        using var auditScope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var audit = await auditScope
            .ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .AuditEvents.SingleAsync(auditEvent =>
                auditEvent.Action == AuditAction.UpdateProperty
                && auditEvent.Outcome == AuditOutcome.Succeeded
            );
        audit.PropertyId.ShouldBe(assignedPropertyId);
        audit.ChangesJson.ShouldContain("Updated name");
    }

    [Test]
    public async Task PropertyLifecycleShouldRequireReasonVersionAndWriteAtomicReasonSnapshot()
    {
        var owner = await CreateUserAsync("lifecycle-owner@local", Roles.Owner);
        var propertyId = await CreatePropertyAsync("LIFE-1");
        var ownerToken = await IssueAccessTokenAsync(owner);
        uint version;
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            version = await scope
                .ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .Properties.Where(property => property.Id == propertyId)
                .Select(property => property.Version)
                .SingleAsync();
        }

        using var deactivate = Authorized(
            HttpMethod.Post,
            $"/api/v1/properties/{propertyId:D}/deactivate",
            ownerToken
        );
        deactivate.Content = JsonContent.Create(
            new { Reason = " Sold by owner ", Version = version }
        );
        using var response = await FunctionalTestSetup.Client.SendAsync(deactivate);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        json.RootElement.GetProperty("status").GetString().ShouldBe("inactive");

        using var scopeCheck = FunctionalTestSetup.ScopeFactory.CreateScope();
        var audit = await scopeCheck
            .ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .AuditEvents.SingleAsync(auditEvent =>
                auditEvent.Action == AuditAction.DeactivateProperty
            );
        audit.BusinessReason.ShouldBe("Sold by owner");
        audit.ResourceReference.ShouldBe("LIFE-1");
        audit.PropertyId.ShouldBe(propertyId);
        audit.Outcome.ShouldBe(AuditOutcome.Succeeded);

        using var staleReactivate = Authorized(
            HttpMethod.Post,
            $"/api/v1/properties/{propertyId:D}/reactivate",
            ownerToken
        );
        staleReactivate.Content = JsonContent.Create(
            new { Reason = "Stale request", Version = version }
        );
        using var staleResponse = await FunctionalTestSetup.Client.SendAsync(staleReactivate);
        staleResponse.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        uint inactiveVersion;
        using (var verify = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            inactiveVersion = await verify
                .ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .Properties.Where(property => property.Id == propertyId)
                .Select(property => property.Version)
                .SingleAsync();
        }
        using var reactivate = Authorized(
            HttpMethod.Post,
            $"/api/v1/properties/{propertyId:D}/reactivate",
            ownerToken
        );
        reactivate.Content = JsonContent.Create(
            new { Reason = "Back in service", Version = inactiveVersion }
        );
        using var reactivatedResponse = await FunctionalTestSetup.Client.SendAsync(reactivate);
        using var reactivatedJson = JsonDocument.Parse(
            await reactivatedResponse.Content.ReadAsStringAsync()
        );
        reactivatedResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        reactivatedJson.RootElement.GetProperty("status").GetString().ShouldBe("active");
    }

    private static async Task<ApplicationUser> CreateUserAsync(string email, string roleName)
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        await scope
            .ServiceProvider.GetRequiredService<ApplicationDbContextInitialiser>()
            .TrySeedAsync();
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            IsActive = true,
        };
        (await manager.CreateAsync(user, ValidPassword)).Succeeded.ShouldBeTrue();
        (await manager.AddToRoleAsync(user, roleName)).Succeeded.ShouldBeTrue();
        return user;
    }

    private static async Task<Guid> CreatePropertyAsync(string code)
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var property = Property.Create(code, code);
        context.Properties.Add(property);
        await context.SaveChangesAsync();
        return property.Id;
    }

    private static async Task<string> IssueAccessTokenAsync(ApplicationUser user)
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var currentUser = await userManager.FindByIdAsync(user.Id.ToString("D"));
        currentUser.ShouldNotBeNull();
        var principal = await scope
            .ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>()
            .CreateUserPrincipalAsync(currentUser);
        var options = scope
            .ServiceProvider.GetRequiredService<IOptionsMonitor<BearerTokenOptions>>()
            .Get(IdentityConstants.BearerScheme);
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
        return options.BearerTokenProtector.Protect(
            new AuthenticationTicket(
                principal,
                new AuthenticationProperties
                {
                    IssuedUtc = now,
                    ExpiresUtc = now.Add(options.BearerTokenExpiration),
                },
                IdentityConstants.BearerScheme
            )
        );
    }

    private static HttpRequestMessage Authorized(HttpMethod method, string path, string token)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    private sealed class RejectingAuditService : IAuditService
    {
        public void StageSucceeded(AuditEventDraft auditEvent)
        {
            throw new InvalidOperationException("Injected audit failure.");
        }

        public Task WriteDeniedAsync(
            AuditEventDraft auditEvent,
            CancellationToken cancellationToken = default
        )
        {
            throw new InvalidOperationException("Injected audit failure.");
        }
    }
}
