using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using BHMS_Backend.Web.Contracts;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace BHMS_Backend.Application.FunctionalTests.Infrastructure;

public class IdentityTests : TestBase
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
            Options.Create(
                new BootstrapOwnerOptions
                {
                    Enabled = true,
                    Email = email,
                    Password = ValidPassword,
                }
            ),
            scope.ServiceProvider.GetRequiredService<IAuditService>()
        );

        await initialiser.TrySeedAsync();
        await initialiser.TrySeedAsync();

        var roleNames = await roleManager
            .Roles.Where(role => role.Name != null)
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
        ((await userManager.GetRolesAsync(owners[0]))).ShouldBe([Roles.Owner]);
        var auditEvent = await context.AuditEvents.SingleAsync();
        auditEvent.Action.ShouldBe(AuditAction.BootstrapOwner);
        auditEvent.Outcome.ShouldBe(AuditOutcome.Succeeded);
        auditEvent.ActorKind.ShouldBe(AuditActorKind.System);
        auditEvent.ResourceId.ShouldBe(owners[0].Id);
        auditEvent.ChangesJson.ShouldNotContain(email);
        auditEvent.ChangesJson.ShouldNotContain(ValidPassword);
    }

    [Test]
    public async Task SeedingShouldAddNewBaselineCapabilitiesButNeverRegrantRemovedOnes()
    {
        await SeedDefaultProfilesAsync();
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var manager = await context.Roles.SingleAsync(role => role.Name == Roles.Manager);
            // A capability added to the catalog after the role was seeded has no row at all.
            await context
                .RolePermissions.Where(mapping =>
                    mapping.RoleId == manager.Id
                    && mapping.PermissionKey == Capabilities.PropertyRead
                )
                .ExecuteDeleteAsync();
            // An administrator's removal keeps the row and deactivates it.
            await context
                .RolePermissions.Where(mapping =>
                    mapping.RoleId == manager.Id
                    && mapping.PermissionKey == Capabilities.PropertyManage
                )
                .ExecuteUpdateAsync(setters =>
                    setters.SetProperty(mapping => mapping.IsActive, false)
                );
        }

        await SeedDefaultProfilesAsync();

        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var mappings = await verify
            .ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .RolePermissions.Where(mapping => mapping.Role.Name == Roles.Manager)
            .ToDictionaryAsync(mapping => mapping.PermissionKey, mapping => mapping.IsActive);
        mappings[Capabilities.PropertyRead].ShouldBeTrue();
        mappings[Capabilities.PropertyManage].ShouldBeFalse();
    }

    [Test]
    public async Task RefreshShouldIssueANewPairThatCanReadTheCurrentUser()
    {
        await SeedDefaultProfilesAsync();
        await CreateUserAsync("refresh-owner@local", Roles.Owner, isActive: true);

        // A separate host has its own rate limiter, so other tests can't exhaust it.
        await using var server = new WebApiFactory(FunctionalTestSetup.ConnectionString);
        using var client = CreateClient(server);
        using var loginResponse = await LoginAsync("refresh-owner@local", ValidPassword, client);
        var tokens = (await loginResponse.Content.ReadFromJsonAsync<AccessTokenResponse>())!;
        loginResponse.Headers.CacheControl!.NoStore.ShouldBeTrue();

        using var refreshResponse = await client.PostAsJsonAsync(
            "/api/v1/users/refresh",
            new { tokens.RefreshToken }
        );
        refreshResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        refreshResponse.Headers.CacheControl!.NoStore.ShouldBeTrue();
        var refreshed = (await refreshResponse.Content.ReadFromJsonAsync<AccessTokenResponse>())!;
        refreshed.AccessToken.ShouldNotBe(tokens.AccessToken);
        refreshed.RefreshToken.ShouldNotBeNullOrWhiteSpace();

        using var currentUserRequest = new HttpRequestMessage(HttpMethod.Get, "/api/v1/users/me");
        currentUserRequest.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            refreshed.AccessToken
        );
        using var currentUserResponse = await client.SendAsync(currentUserRequest);
        currentUserResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Test]
    public async Task RepeatedFailedLoginsShouldLockTheAccount()
    {
        await SeedDefaultProfilesAsync();
        await CreateUserAsync("lockout@local", Roles.Manager, isActive: true);

        // Failed sign-ins are recorded through UserManager, as PasswordSignInAsync does, so the
        // shared login rate limit of the test host doesn't interfere.
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = (await users.FindByEmailAsync("lockout@local"))!;
            for (var attempt = 0; attempt < 5; attempt++)
            {
                (await users.AccessFailedAsync(user)).Succeeded.ShouldBeTrue();
            }
            (await users.IsLockedOutAsync(user)).ShouldBeTrue();
        }

        // Even the right password is refused while locked out.
        using var locked = await LoginAsync("lockout@local", ValidPassword);
        locked.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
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
            var userManager = scope.ServiceProvider.GetRequiredService<
                UserManager<ApplicationUser>
            >();
            var user = await userManager.FindByIdAsync(userId.ToString("D"));
            user.ShouldNotBeNull();
            (
                await userManager.AddToRoleAsync(user, Roles.CashierAccountant)
            ).Succeeded.ShouldBeTrue();
        }

        using var loginResponse = await LoginAsync("current-user@local", ValidPassword);
        var tokens = await loginResponse.Content.ReadFromJsonAsync<AccessTokenResponse>();
        tokens.ShouldNotBeNull();

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/users/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
        using var response = await FunctionalTestSetup.Client.SendAsync(request);
        var actor = await response.Content.ReadFromJsonAsync<CurrentUserResponse>();

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        actor.ShouldNotBeNull();
        actor.Id.ShouldBe(userId);
        actor.DisplayName.ShouldBe("current-user@local");
        actor.IsActive.ShouldBeTrue();
        actor.HasGlobalPropertyAccess.ShouldBeFalse();
        actor.GlobalCapabilities.ShouldBeEmpty();
        actor.AccessVersion.ShouldNotBe(Guid.Empty);
    }

    [Test]
    public async Task AnonymousCurrentUserShouldReturnAuthenticationProblemDetails()
    {
        using var response = await FunctionalTestSetup.Client.GetAsync("/api/v1/users/me");
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        problem.ShouldNotBeNull();
        problem.Extensions["code"]?.ToString().ShouldBe("authentication_required");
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
            isActive: true
        );

        using var loginResponse = await LoginAsync("owner-to-deactivate@local", ValidPassword);
        var tokens = await loginResponse.Content.ReadFromJsonAsync<AccessTokenResponse>();
        tokens.ShouldNotBeNull();

        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var identityService = new UserAccountTestClient(scope.ServiceProvider);
            (
                await identityService.SetStatusAsync(actorId, targetUserId, false)
            ).Value.IsActive.ShouldBeFalse();
        }

        using var refreshResponse = await FunctionalTestSetup.Client.PostAsJsonAsync(
            "/api/v1/users/refresh",
            new { tokens.RefreshToken }
        );
        using var logoutRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/users/logout")
        {
            Content = JsonContent.Create(new { }),
        };
        logoutRequest.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            tokens.AccessToken
        );
        using var authenticatedResponse = await FunctionalTestSetup.Client.SendAsync(logoutRequest);
        using var currentUserRequest = new HttpRequestMessage(HttpMethod.Get, "/api/v1/users/me");
        currentUserRequest.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            tokens.AccessToken
        );
        using var currentUserResponse = await FunctionalTestSetup.Client.SendAsync(
            currentUserRequest
        );

        refreshResponse.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        authenticatedResponse.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        currentUserResponse.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task LogoutShouldEndSessionsOnTheServer()
    {
        await SeedDefaultProfilesAsync();
        await CreateUserAsync("logout-owner@local", Roles.Owner, isActive: true);

        // A separate host has its own rate limiter, so other tests can't exhaust it.
        await using var server = new WebApiFactory(FunctionalTestSetup.ConnectionString);
        using var client = CreateClient(server);
        using var loginResponse = await LoginAsync("logout-owner@local", ValidPassword, client);
        var tokens = await loginResponse.Content.ReadFromJsonAsync<AccessTokenResponse>();
        tokens.ShouldNotBeNull();

        // No body: logout takes none, and an empty object is covered by the inactive-user test.
        using var logoutRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/users/logout");
        logoutRequest.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            tokens.AccessToken
        );
        using var logoutResponse = await client.SendAsync(logoutRequest);

        using var refreshResponse = await client.PostAsJsonAsync(
            "/api/v1/users/refresh",
            new { tokens.RefreshToken }
        );
        using var currentUserRequest = new HttpRequestMessage(HttpMethod.Get, "/api/v1/users/me");
        currentUserRequest.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            tokens.AccessToken
        );
        using var currentUserResponse = await client.SendAsync(currentUserRequest);

        logoutResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        refreshResponse.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        currentUserResponse.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task TokenFromOneServerCopyShouldWorkOnAnother()
    {
        await SeedDefaultProfilesAsync();
        await CreateUserAsync("shared-keys-owner@local", Roles.Owner, isActive: true);

        // Separate hosts have their own rate limiter, so other tests can't exhaust it.
        await using var firstCopy = new WebApiFactory(FunctionalTestSetup.ConnectionString);
        using var firstClient = CreateClient(firstCopy);
        using var loginResponse = await LoginAsync(
            "shared-keys-owner@local",
            ValidPassword,
            firstClient
        );
        var tokens = await loginResponse.Content.ReadFromJsonAsync<AccessTokenResponse>();
        tokens.ShouldNotBeNull();

        await using var secondCopy = new WebApiFactory(FunctionalTestSetup.ConnectionString);
        using var secondClient = CreateClient(secondCopy);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/users/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
        using var response = await secondClient.SendAsync(request);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        // A local developer key folder could also pass the request above.
        (await context.DataProtectionKeys.AnyAsync()).ShouldBeTrue();
    }

    [Test]
    public async Task LastActiveOwnerShouldNotBeDeactivated()
    {
        await SeedDefaultProfilesAsync();
        var ownerId = await CreateUserAsync("last-owner@local", Roles.Owner, isActive: true);

        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var identityService = new UserAccountTestClient(scope.ServiceProvider);

        (await identityService.SetStatusAsync(ownerId, ownerId, false)).Error.Kind.ShouldBe(
            ApplicationErrorKind.Forbidden
        );
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var owner = await userManager.FindByIdAsync(ownerId.ToString("D"));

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
        var firstService = new UserAccountTestClient(firstScope.ServiceProvider);
        var secondService = new UserAccountTestClient(secondScope.ServiceProvider);

        var results = await Task.WhenAll(
            TryDeactivateAsync(firstService, secondOwnerId, firstOwnerId),
            TryDeactivateAsync(secondService, firstOwnerId, secondOwnerId)
        );

        using var verificationScope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = verificationScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var activeOwnerCount = await (
            from user in context.Users
            join userRole in context.UserRoles on user.Id equals userRole.UserId
            join role in context.Roles on userRole.RoleId equals role.Id
            where user.IsActive && role.Name == Roles.Owner
            select user.Id
        ).CountAsync();

        results.Count(result => result).ShouldBe(1);
        results.Count(result => !result).ShouldBe(1);
        activeOwnerCount.ShouldBe(1);
    }

    private static async Task<bool> TryDeactivateAsync(
        UserAccountTestClient accounts,
        Guid actorId,
        Guid targetId
    )
    {
        var result = await accounts.SetStatusAsync(actorId, targetId, false);
        if (result.IsFailure)
        {
            result.Error.Kind.ShouldBeOneOf(
                ApplicationErrorKind.Forbidden,
                ApplicationErrorKind.Lifecycle
            );
        }

        return result.IsSuccess;
    }

    private static async Task SeedDefaultProfilesAsync()
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var initialiser =
            scope.ServiceProvider.GetRequiredService<ApplicationDbContextInitialiser>();

        await initialiser.TrySeedAsync();
    }

    private static async Task<Guid> CreateUserAsync(string email, string role, bool isActive)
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

    private static HttpClient CreateClient(WebApiFactory factory) =>
        factory.CreateClient(
            new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
            }
        );

    private static Task<HttpResponseMessage> LoginAsync(
        string email,
        string password,
        HttpClient? client = null
    )
    {
        return (client ?? FunctionalTestSetup.Client).PostAsJsonAsync(
            "/api/v1/users/login",
            new { Email = email, Password = password }
        );
    }
}
