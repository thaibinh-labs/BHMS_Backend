using System.Data;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.FunctionalTests.Users;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using static BHMS_Backend.Application.FunctionalTests.Access.CapabilityAuthorizationTests;

namespace BHMS_Backend.Application.FunctionalTests.Access;

public sealed class PropertyDelegationContractTests : TestBase
{
    [Test]
    public async Task HttpContractShouldKeepGlobalAndPropertyAdministrationSeparateAndEnforceRevisions()
    {
        var owner = await UserAsync("http-owner", Roles.Owner);
        var admin = await UserAsync("http-admin");
        var staff = await UserAsync("http-staff");
        var p = await PropertyAsync("HTTP-P");
        var q = await PropertyAsync("HTTP-Q");
        Guid cashierId;
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IAccessService>();
            var cashier = await RoleAsync(scope, Roles.CashierAccountant);
            cashierId = cashier.Id;
            var manager = await RoleAsync(scope, Roles.Manager);
            (
                await service.SetUserAccessAsync(
                    owner,
                    admin,
                    await service.GetAccessVersionAsync(admin),
                    false,
                    [
                        new(
                            p,
                            manager.Id,
                            [Capabilities.AccessUsersManage, Capabilities.AccessRolesManage]
                        ),
                    ]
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
        }
        var token = await LoginAsync("http-admin");
        using var current = await SendAsync(
            token,
            HttpMethod.Get,
            $"/api/v1/properties/{p}/access"
        );
        current.StatusCode.ShouldBe(HttpStatusCode.OK);
        var access = await current.Content.ReadFromJsonAsync<PropertyAccess>();
        access.ShouldNotBeNull();
        access.EffectiveCapabilities.ShouldContain(Capabilities.AccessUsersManage);
        // An unknown member is a missing resource, never a lost session.
        using var unknown = await SendAsync(
            token,
            HttpMethod.Get,
            $"/api/v1/properties/{p}/users/{Guid.NewGuid()}/access"
        );
        unknown.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var membership = await SendAsync(
            token,
            HttpMethod.Get,
            $"/api/v1/properties/{p}/users/{staff}/access"
        );
        var member = await membership.Content.ReadFromJsonAsync<PropertyAccess>();
        member.ShouldNotBeNull();
        var memberJson = await membership.Content.ReadAsStringAsync();
        memberJson.ShouldNotContain(q.ToString());
        using (var memberDocument = JsonDocument.Parse(memberJson))
        {
            var displayName = memberDocument.RootElement.GetProperty("displayName").GetString();
            displayName.ShouldNotBeNullOrWhiteSpace();
            displayName.ShouldNotBe(staff.ToString());
        }
        using var update = await SendAsync(
            token,
            HttpMethod.Put,
            $"/api/v1/properties/{p}/users/{staff}/access",
            new
            {
                member.AccessVersion,
                RoleId = cashierId,
                ExtraCapabilities = new[] { Capabilities.AuditRead },
            }
        );
        update.StatusCode.ShouldBe(HttpStatusCode.OK, await update.Content.ReadAsStringAsync());
        using var stale = await SendAsync(
            token,
            HttpMethod.Put,
            $"/api/v1/properties/{p}/users/{staff}/access",
            new
            {
                member.AccessVersion,
                RoleId = cashierId,
                ExtraCapabilities = Array.Empty<string>(),
            }
        );
        stale.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await stale.Content.ReadAsStringAsync()).ShouldContain("concurrency_conflict");
        using var global = await SendAsync(token, HttpMethod.Get, "/api/v1/users");
        global.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var other = await SendAsync(token, HttpMethod.Get, $"/api/v1/properties/{q}/users");
        other.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var local = await SendAsync(
            token,
            HttpMethod.Post,
            $"/api/v1/properties/{p}/roles",
            new { Name = "Local observer", Capabilities = new[] { Capabilities.PropertyRead } }
        );
        local.StatusCode.ShouldBe(HttpStatusCode.OK, await local.Content.ReadAsStringAsync());
        using var shared = await SendAsync(
            token,
            HttpMethod.Put,
            $"/api/v1/properties/{p}/roles/{cashierId}",
            new
            {
                Version = Guid.NewGuid(),
                IsActive = true,
                Capabilities = new[] { Capabilities.PropertyRead },
            }
        );
        shared.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var me = await SendAsync(token, HttpMethod.Get, "/api/v1/users/me");
        using var meJson = JsonDocument.Parse(await me.Content.ReadAsStringAsync());
        meJson.RootElement.TryGetProperty("roles", out _).ShouldBeFalse();
        meJson.RootElement.TryGetProperty("capabilities", out _).ShouldBeFalse();
        meJson.RootElement.GetProperty("globalCapabilities").GetArrayLength().ShouldBe(0);
        meJson.RootElement.GetProperty("accessVersion").GetGuid().ShouldNotBe(Guid.Empty);
        using var openApiResponse = await FunctionalTestSetup.Client.GetAsync("/openapi/v1.json");
        using var api = JsonDocument.Parse(await openApiResponse.Content.ReadAsStringAsync());
        var paths = api.RootElement.GetProperty("paths");
        paths
            .TryGetProperty("/api/v1/properties/{propertyId}/users/{userId}/access", out var path)
            .ShouldBeTrue();
        path.GetProperty("put")
            .GetProperty("responses")
            .TryGetProperty("409", out _)
            .ShouldBeTrue();
        api.RootElement.GetProperty("components")
            .GetProperty("schemas")
            .GetProperty("ReplaceMemberAccessRequest")
            .GetProperty("properties")
            .TryGetProperty("roleId", out _)
            .ShouldBeTrue();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task AuditOrInvalidationFailureShouldRollbackMembershipGrantsAndSecurityStamp(
        bool failInvalidation
    )
    {
        var owner = await UserAsync("failure-owner", Roles.Owner);
        var staff = await UserAsync("failure-staff");
        var p = await PropertyAsync("FAILURE");
        Guid roleId;
        Guid revision;
        string? stamp;
        using (var setup = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var service = setup.ServiceProvider.GetRequiredService<IAccessService>();
            var cashier = await RoleAsync(setup, Roles.CashierAccountant);
            roleId = cashier.Id;
            (
                await service.SetUserAccessAsync(
                    owner,
                    staff,
                    await service.GetAccessVersionAsync(staff),
                    false,
                    [new(p, roleId, [])]
                )
            ).ShouldSucceed();
            revision = await service.GetAccessVersionAsync(staff);
            stamp = await setup
                .ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .Users.Where(user => user.Id == staff)
                .Select(user => user.SecurityStamp)
                .SingleAsync();
        }
        using (var mutation = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var services = mutation.ServiceProvider;
            var manager = services.GetRequiredService<UserManager<ApplicationUser>>();
            var audit = services.GetRequiredService<IAuditService>();
            if (failInvalidation)
            {
                manager.UserValidators.Add(new RejectingUserValidator());
            }
            else
            {
                var rejecting = new Mock<IAuditService>();
                rejecting
                    .Setup(service => service.StageSucceeded(It.IsAny<AuditEventDraft>()))
                    .Throws(new InvalidOperationException("Injected audit failure"));
                audit = rejecting.Object;
            }
            var service = new AccessService(
                services.GetRequiredService<ApplicationDbContext>(),
                services.GetRequiredService<RoleManager<ApplicationRole>>(),
                manager,
                audit,
                services.GetRequiredService<TimeProvider>(),
                services.GetRequiredService<IHostEnvironment>(),
                services.GetRequiredService<IDatabaseExceptionClassifier>(),
                new MutationExecutor(
                    services.GetRequiredService<ApplicationDbContext>(),
                    services.GetRequiredService<IDatabaseExceptionClassifier>(),
                    audit
                )
            );
            await Should.ThrowAsync<InvalidOperationException>(() =>
                service.SetMemberAccessAsync(
                    owner,
                    p,
                    staff,
                    revision,
                    roleId,
                    [Capabilities.AuditRead]
                )
            );
        }
        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var target = await context.Users.SingleAsync(user => user.Id == staff);
        target.AccessVersion.ShouldBe(revision);
        target.SecurityStamp.ShouldBe(stamp);
        (
            await context.UserPropertyGrants.AnyAsync(grant =>
                grant.UserId == staff && grant.IsActive
            )
        ).ShouldBeFalse();
        (
            await context.AuditEvents.AnyAsync(item =>
                item.Action == "access.property.replace" && item.Outcome == AuditOutcome.Succeeded
            )
        ).ShouldBeFalse();
    }

    [Test]
    public async Task DevelopmentResetShouldPreserveOwnersRecordsHistoryAndRequireValidStaffReactivation()
    {
        var owner = await UserAsync("reset-owner", Roles.Owner);
        var inactiveOwner = await UserAsync("reset-inactive-owner", Roles.Owner);
        var staff = await UserAsync("reset-staff", Roles.Manager);
        var p = await PropertyAsync("RESET");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<ApplicationDbContext>();
        var service = services.GetRequiredService<IAccessService>();
        var manager = await RoleAsync(scope, Roles.Manager);
        (
            await service.SetUserAccessAsync(
                owner,
                staff,
                await service.GetAccessVersionAsync(staff),
                false,
                [new(p, manager.Id, [Capabilities.AuditRead])]
            )
        ).ShouldSucceed();
        (
            await new UserAccountTestClient(services).SetStatusAsync(owner, inactiveOwner, false)
        ).Value.IsActive.ShouldBeFalse();
        var auditCount = await context.AuditEvents.CountAsync();
        var production = new Mock<IHostEnvironment>();
        production.SetupGet(env => env.EnvironmentName).Returns(Environments.Production);
        var forbidden = new AccessService(
            context,
            services.GetRequiredService<RoleManager<ApplicationRole>>(),
            services.GetRequiredService<UserManager<ApplicationUser>>(),
            services.GetRequiredService<IAuditService>(),
            services.GetRequiredService<TimeProvider>(),
            production.Object,
            services.GetRequiredService<IDatabaseExceptionClassifier>(),
            new MutationExecutor(
                context,
                services.GetRequiredService<IDatabaseExceptionClassifier>(),
                services.GetRequiredService<IAuditService>()
            )
        );
        (await forbidden.ResetDevelopmentAccessAsync(owner)).Error.Kind.ShouldBe(
            ApplicationErrorKind.Forbidden
        );
        (await service.ResetDevelopmentAccessAsync(owner)).ShouldSucceed();
        (await service.HasGlobalPropertyAccessAsync(owner)).ShouldBeTrue();
        (
            (await service.GetUserAccessAsync(owner, inactiveOwner)).ShouldSucceed()
        ).IsGlobalOwner.ShouldBeTrue();
        (await context.Properties.AnyAsync(property => property.Id == p)).ShouldBeTrue();
        (await context.Users.SingleAsync(user => user.Id == staff)).IsActive.ShouldBeFalse();
        (await context.UserPropertyScopes.AnyAsync(item => item.IsActive)).ShouldBeFalse();
        (await context.AuditEvents.CountAsync()).ShouldBe(auditCount + 1);
        var identity = new UserAccountTestClient(services);
        (await identity.SetStatusAsync(owner, staff, true)).Error.Kind.ShouldBe(
            ApplicationErrorKind.Lifecycle
        );
        (
            await service.SetUserAccessAsync(
                owner,
                staff,
                await service.GetAccessVersionAsync(staff),
                false,
                [new(p, manager.Id, [])]
            )
        ).ShouldSucceed();
        (await identity.SetStatusAsync(owner, staff, true)).Value.IsActive.ShouldBeTrue();
        ((await service.GetPropertyAccessAsync(staff, p)).ShouldSucceed()).RoleId.ShouldBe(
            manager.Id
        );
        (await identity.SetStatusAsync(owner, owner, false)).Error.Kind.ShouldBe(
            ApplicationErrorKind.Forbidden
        );
    }

    [Test]
    public async Task PropertyMutationAuthorizationLocksShouldSerializeWithRoleRevocation()
    {
        var owner = await UserAsync("lock-owner", Roles.Owner);
        var staff = await UserAsync("lock-staff");
        var p = await PropertyAsync("LOCK");
        Guid roleId;
        Guid roleVersion;
        using (var setup = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var service = setup.ServiceProvider.GetRequiredService<IAccessService>();
            var role = (
                await service.CreatePropertyRoleAsync(
                    owner,
                    p,
                    "Operator",
                    [Capabilities.PropertyRead, Capabilities.PropertyManage]
                )
            ).ShouldSucceed();
            roleId = role.Id;
            roleVersion = role.Version;
            (
                await service.SetUserAccessAsync(
                    owner,
                    staff,
                    await service.GetAccessVersionAsync(staff),
                    false,
                    [new(p, roleId, [])]
                )
            ).ShouldSucceed();
        }
        using var mutation = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = mutation.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await using var transaction = await context.Database.BeginTransactionAsync(
            IsolationLevel.Serializable
        );
        var access = (
            await mutation
                .ServiceProvider.GetRequiredService<IAccessService>()
                .GetPropertyAccessAsync(staff, p)
        ).ShouldSucceed();
        access.EffectiveCapabilities.ShouldContain(Capabilities.PropertyManage);
        using var edit = FunctionalTestSetup.ScopeFactory.CreateScope();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var revoke = Task.Run(async () =>
        {
            started.SetResult();
            return (
                await edit
                    .ServiceProvider.GetRequiredService<IAccessService>()
                    .UpdateRoleAsync(owner, roleId, roleVersion, [Capabilities.PropertyRead], true)
            ).ShouldSucceed();
        });
        await started.Task;
        (await DatabaseLocks.SomeoneIsWaitingAsync()).ShouldBeTrue("the role edit must wait");
        revoke.IsCompleted.ShouldBeFalse();
        var property = await context.Properties.SingleAsync(item => item.Id == p);
        property.UpdateDetails("Before revocation", null, null);
        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        await revoke.WaitAsync(TimeSpan.FromSeconds(15));
        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        (
            (
                await verify
                    .ServiceProvider.GetRequiredService<IAccessService>()
                    .GetPropertyAccessAsync(staff, p)
            ).ShouldSucceed()
        ).EffectiveCapabilities.ShouldNotContain(Capabilities.PropertyManage);
    }

    [Test]
    public async Task DelegationStartedDuringRoleRevocationShouldRebuildActorAccessAfterCommit()
    {
        var owner = await UserAsync("race-owner", Roles.Owner);
        var admin = await UserAsync("race-admin");
        var target = await UserAsync("race-target");
        var p = await PropertyAsync("DELEGATION-RACE");
        RoleAccessDto adminRole;
        RoleAccessDto reader;
        Guid targetVersion;
        using (var setup = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var access = setup.ServiceProvider.GetRequiredService<IAccessService>();
            adminRole = (
                await access.CreatePropertyRoleAsync(
                    owner,
                    p,
                    "Administrator",
                    [
                        Capabilities.PropertyRead,
                        Capabilities.AccessUsersManage,
                        Capabilities.AuditRead,
                    ]
                )
            ).ShouldSucceed();
            reader = (
                await access.CreatePropertyRoleAsync(
                    owner,
                    p,
                    "Reader",
                    [Capabilities.PropertyRead]
                )
            ).ShouldSucceed();
            (
                await access.SetUserAccessAsync(
                    owner,
                    admin,
                    await access.GetAccessVersionAsync(admin),
                    false,
                    [new(p, adminRole.Id, [])]
                )
            ).ShouldSucceed();
            (
                await access.SetUserAccessAsync(
                    owner,
                    target,
                    await access.GetAccessVersionAsync(target),
                    false,
                    [new(p, reader.Id, [])]
                )
            ).ShouldSucceed();
            targetVersion = await access.GetAccessVersionAsync(target);
        }
        using var roleScope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var services = roleScope.ServiceProvider;
        using var barrier = new BarrierAuditService(services.GetRequiredService<IAuditService>());
        var editor = new AccessService(
            services.GetRequiredService<ApplicationDbContext>(),
            services.GetRequiredService<RoleManager<ApplicationRole>>(),
            services.GetRequiredService<UserManager<ApplicationUser>>(),
            barrier,
            services.GetRequiredService<TimeProvider>(),
            services.GetRequiredService<IHostEnvironment>(),
            services.GetRequiredService<IDatabaseExceptionClassifier>(),
            new MutationExecutor(
                services.GetRequiredService<ApplicationDbContext>(),
                services.GetRequiredService<IDatabaseExceptionClassifier>(),
                barrier
            )
        );
        var edit = Task.Run(() =>
            editor.UpdateRoleAsync(
                owner,
                adminRole.Id,
                adminRole.Version,
                [Capabilities.PropertyRead, Capabilities.AccessUsersManage],
                true
            )
        );
        try
        {
            await barrier.Reached.Task.WaitAsync(TimeSpan.FromSeconds(15));
            using var delegateScope = FunctionalTestSetup.ScopeFactory.CreateScope();
            var attempted = delegateScope
                .ServiceProvider.GetRequiredService<IAccessService>()
                .SetMemberAccessAsync(
                    admin,
                    p,
                    target,
                    targetVersion,
                    reader.Id,
                    [Capabilities.AuditRead]
                );
            (await DatabaseLocks.SomeoneIsWaitingAsync()).ShouldBeTrue(
                "the member write must wait for the role edit"
            );
            attempted.IsCompleted.ShouldBeFalse();
            barrier.Release.Set();
            await edit.WaitAsync(TimeSpan.FromSeconds(15));
            (await attempted).Error.Kind.ShouldBe(ApplicationErrorKind.Forbidden);
        }
        finally
        {
            barrier.Release.Set();
            await edit.WaitAsync(TimeSpan.FromSeconds(15));
        }
        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        (
            (
                await verify
                    .ServiceProvider.GetRequiredService<IAccessService>()
                    .GetPropertyAccessAsync(target, p)
            ).ShouldSucceed()
        ).ExtraCapabilities.ShouldBeEmpty();
    }

    [Test]
    public async Task LocalRoleEditShouldInvalidateOnlyAssignedUsersAndRejectRemovingTheirLastReadableAccess()
    {
        var owner = await UserAsync("local-owner", Roles.Owner);
        var staff = await UserAsync("local-staff");
        var other = await UserAsync("local-other");
        var p = await PropertyAsync("LOCAL-P");
        var q = await PropertyAsync("LOCAL-Q");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IAccessService>();
        var role = (
            await service.CreatePropertyRoleAsync(owner, p, "Reader", [Capabilities.PropertyRead])
        ).ShouldSucceed();
        var manager = await RoleAsync(scope, Roles.Manager);
        (
            await service.SetUserAccessAsync(
                owner,
                staff,
                await service.GetAccessVersionAsync(staff),
                false,
                [new(p, role.Id, [])]
            )
        ).ShouldSucceed();
        (
            await service.SetUserAccessAsync(
                owner,
                other,
                await service.GetAccessVersionAsync(other),
                false,
                [new(q, manager.Id, [])]
            )
        ).ShouldSucceed();
        var otherVersion = await service.GetAccessVersionAsync(other);
        var staffVersion = await service.GetAccessVersionAsync(staff);
        var edited = (
            await service.UpdateRoleAsync(
                owner,
                role.Id,
                role.Version,
                [Capabilities.PropertyRead, Capabilities.TenantSensitiveRead],
                true
            )
        ).ShouldSucceed();
        (await service.GetAccessVersionAsync(staff)).ShouldNotBe(staffVersion);
        (await service.GetAccessVersionAsync(other)).ShouldBe(otherVersion);
        (
            await service.UpdateRoleAsync(owner, role.Id, edited.Version, [], false)
        ).Error.Kind.ShouldBe(ApplicationErrorKind.Validation);
        (
            (await service.GetPropertyAccessAsync(staff, p)).ShouldSucceed()
        ).EffectiveCapabilities.ShouldContain(Capabilities.PropertyRead);
    }

    private sealed class BarrierAuditService(IAuditService inner) : IAuditService, IDisposable
    {
        public TaskCompletionSource Reached { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public ManualResetEventSlim Release { get; } = new(false);

        public void StageSucceeded(AuditEventDraft draft)
        {
            inner.StageSucceeded(draft);
            Reached.TrySetResult();
            if (!Release.Wait(TimeSpan.FromSeconds(15)))
            {
                throw new TimeoutException("Test barrier was not released.");
            }
        }

        public Task WriteDeniedAsync(
            AuditEventDraft draft,
            CancellationToken cancellationToken = default
        ) => inner.WriteDeniedAsync(draft, cancellationToken);

        public void Dispose() => Release.Dispose();
    }

    private static async Task<string> LoginAsync(string name)
    {
        using var response = await FunctionalTestSetup.Client.PostAsJsonAsync(
            "/api/v1/users/login",
            new { Email = name + "@local", Password = "CapabilityTesting1234!" }
        );
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<AccessTokenResponse>())!.AccessToken;
    }

    private static async Task<HttpResponseMessage> SendAsync(
        string token,
        HttpMethod method,
        string path,
        object? body = null
    )
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }
        return await FunctionalTestSetup.Client.SendAsync(request);
    }

    private sealed class RejectingUserValidator : IUserValidator<ApplicationUser>
    {
        public Task<IdentityResult> ValidateAsync(
            UserManager<ApplicationUser> manager,
            ApplicationUser user
        ) =>
            Task.FromResult(
                IdentityResult.Failed(
                    new IdentityError
                    {
                        Code = "InjectedFailure",
                        Description = "Injected invalidation failure",
                    }
                )
            );
    }
}
