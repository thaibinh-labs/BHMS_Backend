using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using BHMS_Backend.Infrastructure.Auditing;
using BHMS_Backend.Web.Endpoints;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace BHMS_Backend.Application.FunctionalTests.Infrastructure;

public class IdentityP1Tests : TestBase
{
    private const string ValidPassword = "IdentityP1Testing1234!";

    [Test]
    public async Task BootstrapShouldSeedDefaultProfilesAndCreateOneActiveOwnerOnce()
    {
        const string email = "bootstrap-owner@local";

        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var initialiser = new ApplicationDbContextInitialiser(
            NullLogger<ApplicationDbContextInitialiser>.Instance,
            context,
            roleManager,
            userManager,
            Options.Create(new BootstrapOwnerOptions
            {
                Enabled = true,
                Email = email,
                Password = ValidPassword,
            }),
            scope.ServiceProvider.GetRequiredService<IAuditService>());

        await initialiser.TrySeedAsync();
        await initialiser.TrySeedAsync();

        var roleNames = await roleManager.Roles
            .Where(role => role.Name != null)
            .Select(role => role.Name!)
            .OrderBy(role => role)
            .ToListAsync();
        var owners = await userManager.GetUsersInRoleAsync(Roles.Owner);

        foreach (var defaultProfile in Roles.DefaultProfiles)
        {
            roleNames.ShouldContain(defaultProfile);
        }
        owners.ShouldHaveSingleItem();
        owners[0].Email.ShouldBe(email);
        owners[0].IsActive.ShouldBeTrue();
        (await userManager.GetRolesAsync(owners[0])).ShouldBe([Roles.Owner]);
        var auditEvent = await context.AuditEvents.SingleAsync();
        auditEvent.Action.ShouldBe(AuditAction.BootstrapOwner);
        auditEvent.Outcome.ShouldBe(AuditOutcome.Succeeded);
        auditEvent.ActorKind.ShouldBe(AuditActorKind.System);
        auditEvent.ResourceId.ShouldBe(owners[0].Id);
        auditEvent.ChangesJson.ShouldNotContain(email);
        auditEvent.ChangesJson.ShouldNotContain(ValidPassword);
    }

    [Test]
    public async Task ActiveOwnerShouldReceiveBearerTokens()
    {
        await SeedDefaultProfilesAsync();
        await CreateUserAsync("active-owner@local", Roles.Owner, isActive: true);

        using var response = await LoginAsync("active-owner@local", ValidPassword);
        var tokens = await response.Content.ReadFromJsonAsync<AccessTokenResponse>();

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        tokens.ShouldNotBeNull();
        tokens.AccessToken.ShouldNotBeNullOrWhiteSpace();
        tokens.RefreshToken.ShouldNotBeNullOrWhiteSpace();
    }

    [Test]
    public async Task CurrentUserShouldReturnServerDerivedActiveRolesAndCapabilities()
    {
        await SeedDefaultProfilesAsync();
        var userId = await CreateUserAsync("current-user@local", Roles.Manager, isActive: true);

        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await userManager.FindByIdAsync(userId.ToString("D"));
            user.ShouldNotBeNull();
            (await userManager.AddToRoleAsync(user, Roles.CashierAccountant)).Succeeded.ShouldBeTrue();
        }

        using var loginResponse = await LoginAsync("current-user@local", ValidPassword);
        var tokens = await loginResponse.Content.ReadFromJsonAsync<AccessTokenResponse>();
        tokens.ShouldNotBeNull();

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/Users/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
        using var response = await FunctionalTestSetup.Client.SendAsync(request);
        var actor = await response.Content.ReadFromJsonAsync<CurrentUserResponse>();

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        actor.ShouldNotBeNull();
        actor.Id.ShouldBe(userId);
        actor.DisplayName.ShouldBe("current-user@local");
        actor.IsActive.ShouldBeTrue();
        actor.Roles.ShouldBe([Roles.CashierAccountant, Roles.Manager]);
        actor.Capabilities.ShouldBe(
            CapabilityCatalog.DefaultRoleMappings[Roles.Manager]
                .Union(CapabilityCatalog.DefaultRoleMappings[Roles.CashierAccountant])
                .OrderBy(capability => capability, StringComparer.Ordinal)
                .ToArray());
    }

    [Test]
    public async Task AnonymousCurrentUserShouldReturnAuthenticationProblemDetails()
    {
        using var response = await FunctionalTestSetup.Client.GetAsync("/api/Users/me");
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        problem.ShouldNotBeNull();
        ((JsonElement)problem.Extensions["code"]!).GetString().ShouldBe("authentication_required");
    }

    [Test]
    public async Task LoginFailureShouldNotRevealWhetherAccountExistsOrIsInactive()
    {
        await SeedDefaultProfilesAsync();
        await CreateUserAsync("inactive-owner@local", Roles.Owner, isActive: false);

        using var inactiveResponse = await LoginAsync("inactive-owner@local", ValidPassword);
        using var missingResponse = await LoginAsync("missing-owner@local", ValidPassword);
        var inactiveProblem = await inactiveResponse.Content.ReadFromJsonAsync<ProblemDetails>();
        var missingProblem = await missingResponse.Content.ReadFromJsonAsync<ProblemDetails>();

        inactiveResponse.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        missingResponse.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        inactiveProblem.ShouldNotBeNull();
        missingProblem.ShouldNotBeNull();
        inactiveProblem.Status.ShouldBe(missingProblem.Status);
        inactiveProblem.Title.ShouldBe(missingProblem.Title);
        inactiveProblem.Detail.ShouldBe(missingProblem.Detail);
        inactiveProblem.Type.ShouldBe(missingProblem.Type);
    }

    [Test]
    public async Task InactiveUserShouldNotRefreshOrUseAnExistingAccessToken()
    {
        await SeedDefaultProfilesAsync();
        var actorId = await CreateUserAsync("remaining-owner@local", Roles.Owner, isActive: true);
        var targetUserId = await CreateUserAsync(
            "owner-to-deactivate@local",
            Roles.Owner,
            isActive: true);

        using var loginResponse = await LoginAsync("owner-to-deactivate@local", ValidPassword);
        var tokens = await loginResponse.Content.ReadFromJsonAsync<AccessTokenResponse>();
        tokens.ShouldNotBeNull();

        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var identityService = scope.ServiceProvider.GetRequiredService<IIdentityService>();
            (await identityService.SetActiveAsync(actorId, targetUserId, false)).Succeeded.ShouldBeTrue();
        }

        using var refreshResponse = await FunctionalTestSetup.Client.PostAsJsonAsync(
            "/api/Users/refresh",
            new { tokens.RefreshToken });
        using var logoutRequest = new HttpRequestMessage(HttpMethod.Post, "/api/Users/logout")
        {
            Content = JsonContent.Create(new { }),
        };
        logoutRequest.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            tokens.AccessToken);
        using var authenticatedResponse = await FunctionalTestSetup.Client.SendAsync(logoutRequest);
        using var currentUserRequest = new HttpRequestMessage(HttpMethod.Get, "/api/Users/me");
        currentUserRequest.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            tokens.AccessToken);
        using var currentUserResponse = await FunctionalTestSetup.Client.SendAsync(currentUserRequest);

        refreshResponse.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        authenticatedResponse.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        currentUserResponse.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task LastActiveOwnerShouldNotBeDeactivated()
    {
        await SeedDefaultProfilesAsync();
        var ownerId = await CreateUserAsync("last-owner@local", Roles.Owner, isActive: true);

        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var identityService = scope.ServiceProvider.GetRequiredService<IIdentityService>();

        var deactivate = await identityService.SetActiveAsync(ownerId, ownerId, false);
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var owner = await userManager.FindByIdAsync(ownerId.ToString("D"));

        deactivate.Succeeded.ShouldBeFalse();
        deactivate.Errors.ShouldContain(IdentityService.LastActiveOwnerError);
        owner.ShouldNotBeNull();
        owner.IsActive.ShouldBeTrue();
        (await userManager.IsInRoleAsync(owner, Roles.Owner)).ShouldBeTrue();
    }

    [Test]
    public async Task ConcurrentDeactivationShouldKeepOneActiveOwner()
    {
        await SeedDefaultProfilesAsync();
        var firstOwnerId = await CreateUserAsync("concurrent-owner-1@local", Roles.Owner, true);
        var secondOwnerId = await CreateUserAsync("concurrent-owner-2@local", Roles.Owner, true);

        using var firstScope = FunctionalTestSetup.ScopeFactory.CreateScope();
        using var secondScope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var firstService = firstScope.ServiceProvider.GetRequiredService<IIdentityService>();
        var secondService = secondScope.ServiceProvider.GetRequiredService<IIdentityService>();

        var results = await Task.WhenAll(
            firstService.SetActiveAsync(secondOwnerId, firstOwnerId, false),
            secondService.SetActiveAsync(firstOwnerId, secondOwnerId, false));

        using var verificationScope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = verificationScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var activeOwnerCount = await (
            from user in context.Users
            join userRole in context.UserRoles on user.Id equals userRole.UserId
            join role in context.Roles on userRole.RoleId equals role.Id
            where user.IsActive && role.Name == Roles.Owner
            select user.Id)
            .CountAsync();

        results.Count(result => result.Succeeded).ShouldBe(1);
        results.Count(result => !result.Succeeded).ShouldBe(1);
        activeOwnerCount.ShouldBe(1);
    }

    private static async Task SeedDefaultProfilesAsync()
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var initialiser = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContextInitialiser>();

        await initialiser.TrySeedAsync();
    }

    private static async Task<Guid> CreateUserAsync(
        string email,
        string role,
        bool isActive)
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            IsActive = isActive,
        };

        var createResult = await userManager.CreateAsync(user, ValidPassword);
        createResult.Succeeded.ShouldBeTrue();
        var roleResult = await userManager.AddToRoleAsync(user, role);
        roleResult.Succeeded.ShouldBeTrue();

        return user.Id;
    }

    private static Task<HttpResponseMessage> LoginAsync(string email, string password)
    {
        return FunctionalTestSetup.Client.PostAsJsonAsync(
            "/api/Users/login",
            new { Email = email, Password = password });
    }
}
