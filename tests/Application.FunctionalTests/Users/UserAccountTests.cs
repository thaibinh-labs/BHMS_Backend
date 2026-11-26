using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.FunctionalTests.Access;
using BHMS_Backend.Application.Users;
using BHMS_Backend.Application.Users.Auditing;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using static BHMS_Backend.Application.FunctionalTests.Properties.HierarchyTestSupport;

namespace BHMS_Backend.Application.FunctionalTests.Users;

public sealed class UserAccountTests : TestBase
{
    private const string Password = "SyntheticCredential1234!";
    private const string NewPassword = "SyntheticReplacement5678!";
    private WebApiFactory _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void StartAccountHttpHost()
    {
        // A real, separate host keeps these credential scenarios independent of the shared
        // suite's per-IP rate limit without changing the production limiter.
        _factory = new WebApiFactory(FunctionalTestSetup.ConnectionString);
        _client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
                AllowAutoRedirect = false,
            }
        );
    }

    [OneTimeTearDown]
    public async Task StopAccountHttpHost()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Test]
    public async Task HttpCreationProfileAndLifecycleShouldExposeOnlyAccountContracts()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var token = await TokenAsync(owner);
        using var created = await SendAsync(
            token,
            HttpMethod.Post,
            "/api/v1/users",
            OwnerRequest("  Person@example.com  ")
        );
        var account = await ReadAsync<UserAccountDto>(created, HttpStatusCode.Created);
        created.Headers.Location!.OriginalString.ShouldBe($"/api/v1/users/{account.Id:D}");
        account.LoginIdentifier.ShouldBe("Person@example.com");
        account.DisplayName.ShouldBe("Nguyễn Bình");
        account.IsGlobalOwner.ShouldBeTrue();
        account.IsActive.ShouldBeTrue();
        account.CreatedByUserId.ShouldBe(owner);
        account.CreatedAtUtc.ShouldNotBeNull();
        using var detail = await SendAsync(token, HttpMethod.Get, $"/api/v1/users/{account.Id}");
        var json = await detail.Content.ReadAsStringAsync();
        json.ShouldNotContain(Password);
        json.ShouldNotContain("securityStamp");
        json.ShouldNotContain("passwordHash");
        using var login = await _client.PostAsJsonAsync(
            "/api/v1/users/login",
            new { Email = "Person@example.com", Password }
        );
        login.StatusCode.ShouldBe(HttpStatusCode.OK);
        var targetToken = await TokenAsync(account.Id);
        using var edited = await SendAsync(
            token,
            HttpMethod.Put,
            $"/api/v1/users/{account.Id}",
            new
            {
                account.AccessVersion,
                DisplayName = "Updated name",
                Reason = "Profile correction",
            }
        );
        var updated = await ReadAsync<UserAccountDto>(edited);
        updated.AccessVersion.ShouldNotBe(account.AccessVersion);
        updated.LoginIdentifier.ShouldBe(account.LoginIdentifier);
        using var me = await SendAsync(targetToken, HttpMethod.Get, "/api/v1/users/me");
        me.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await me.Content.ReadAsStringAsync()).ShouldContain("Updated name");
        using var search = await SendAsync(
            token,
            HttpMethod.Get,
            "/api/v1/users?search=Updated%20name"
        );
        (await ReadAsync<PagedResult<AccessUserSummaryDto>>(search)).TotalCount.ShouldBe(1);
        using var disabled = await SendAsync(
            token,
            HttpMethod.Post,
            $"/api/v1/users/{account.Id}/deactivate",
            new { updated.AccessVersion, Reason = "Staff departure" }
        );
        var inactive = await ReadAsync<UserAccountDto>(disabled);
        inactive.IsActive.ShouldBeFalse();
        using var denied = await SendAsync(targetToken, HttpMethod.Get, "/api/v1/users/me");
        denied.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using var noop = await SendAsync(
            token,
            HttpMethod.Post,
            $"/api/v1/users/{account.Id}/deactivate",
            new { inactive.AccessVersion, Reason = "Already inactive" }
        );
        (await ReadAsync<UserAccountDto>(noop)).AccessVersion.ShouldBe(inactive.AccessVersion);
        using var stale = await SendAsync(
            token,
            HttpMethod.Post,
            $"/api/v1/users/{account.Id}/deactivate",
            new { updated.AccessVersion, Reason = "Stale view" }
        );
        await ProblemAsync(stale, HttpStatusCode.Conflict, "concurrency_conflict");
        using var staleProblem = JsonDocument.Parse(await stale.Content.ReadAsStringAsync());
        staleProblem.RootElement.TryGetProperty("currentVersion", out _).ShouldBeFalse();
        using var enabled = await SendAsync(
            token,
            HttpMethod.Post,
            $"/api/v1/users/{account.Id}/reactivate",
            new { inactive.AccessVersion, Reason = "Return" }
        );
        (await ReadAsync<UserAccountDto>(enabled)).IsActive.ShouldBeTrue();
    }

    [Test]
    public async Task StatusChangeShouldNotStoreTheFallbackDisplayName()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var token = await TokenAsync(owner);
        var staff = await TestApp.RunAsUserAsync("unnamed@example.com", Password, []);
        var before = await TestApp.FindAsync<ApplicationUser>(staff);
        before!.DisplayName.ShouldBeNull();

        using var disabled = await SendAsync(
            token,
            HttpMethod.Post,
            $"/api/v1/users/{staff}/deactivate",
            new { before.AccessVersion, Reason = "Staff departure" }
        );

        (await ReadAsync<UserAccountDto>(disabled)).IsActive.ShouldBeFalse();
        (await TestApp.FindAsync<ApplicationUser>(staff))!.DisplayName.ShouldBeNull();
    }

    [Test]
    public async Task StaffOnboardingShouldReuseContextualRolesGrantsAndSearchScoping()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = Property.Create("ONBOARD", "Onboard");
        await TestApp.AddAsync(property);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        var accounts = new UserAccountTestClient(services);
        var access = services.GetRequiredService<IAccessService>();
        var role = (
            await access.CreatePropertyRoleAsync(
                owner,
                property.Id,
                "Reader",
                [Capabilities.PropertyRead]
            )
        ).ShouldSucceed();
        var request = new CreateUserAccountCommand(
            new("staff@example.com", "Nhân viên"),
            new(Password),
            new(false, [new(property.Id, role.Id, [Capabilities.AuditRead])]),
            "Onboarding"
        );
        var staff = await accounts.CreateAccountAsync(owner, request);
        staff.Value.Assignments.Single().RoleId.ShouldBe(role.Id);
        var current = (
            await access.GetPropertyAccessAsync(staff.Value.Id, property.Id)
        ).ShouldSucceed();
        current.EffectiveCapabilities.ShouldBe(
            [Capabilities.AuditRead, Capabilities.PropertyRead],
            ignoreOrder: true
        );
        (
            (await access.GetUsersAsync(owner, property.Id, "Nhân viên", 1, 20)).ShouldSucceed()
        ).TotalCount.ShouldBe(1);
        var other = Property.Create("OTHER", "Other");
        await TestApp.AddAsync(other);
        (
            (await access.GetUsersAsync(owner, other.Id, "Nhân viên", 1, 20)).ShouldSucceed()
        ).TotalCount.ShouldBe(0);
        (
            await accounts.CreateAccountAsync(
                owner,
                request with
                {
                    Profile = new("invalid@example.com", "Invalid"),
                    Access = new(false, [new(other.Id, role.Id, [])]),
                }
            )
        ).Error.Kind.ShouldBe(ApplicationErrorKind.Validation);
        (
            await services
                .GetRequiredService<ApplicationDbContext>()
                .Users.AnyAsync(user => user.UserName == "invalid@example.com")
        ).ShouldBeFalse();
    }

    [Test]
    public async Task PropertyDelegateShouldBeDeniedEveryGlobalAccountOperation()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var p = Property.Create("DELEGATE", "Delegate");
        await TestApp.AddAsync(p);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        var accounts = new UserAccountTestClient(services);
        var access = services.GetRequiredService<IAccessService>();
        var role = (
            await access.CreatePropertyRoleAsync(
                owner,
                p.Id,
                "Delegate",
                [Capabilities.PropertyRead, Capabilities.AccessUsersManage]
            )
        ).ShouldSucceed();
        var staff = await accounts.CreateAccountAsync(
            owner,
            new(
                new("delegate@example.com", "Delegate"),
                new(Password),
                new(false, [new(p.Id, role.Id, [])]),
                "Onboarding"
            )
        );
        var token = await TokenAsync(staff.Value.Id);
        var writes = new (HttpMethod Method, string Path, object? Body)[]
        {
            (HttpMethod.Post, "/api/v1/users", OwnerRequest("denied@example.com")),
            (HttpMethod.Get, $"/api/v1/users/{owner}", null),
            (
                HttpMethod.Put,
                $"/api/v1/users/{owner}",
                new
                {
                    AccessVersion = Guid.NewGuid(),
                    DisplayName = "Denied",
                    Reason = "Denied",
                }
            ),
            (
                HttpMethod.Post,
                $"/api/v1/users/{owner}/deactivate",
                new { AccessVersion = Guid.NewGuid(), Reason = "Denied" }
            ),
            (
                HttpMethod.Post,
                $"/api/v1/users/{owner}/reactivate",
                new { AccessVersion = Guid.NewGuid(), Reason = "Denied" }
            ),
            (
                HttpMethod.Post,
                $"/api/v1/users/{owner}/reset-password",
                new
                {
                    AccessVersion = Guid.NewGuid(),
                    NewPassword,
                    Reason = "Denied",
                }
            ),
        };
        foreach (var write in writes)
        {
            using var response = await SendAsync(token, write.Method, write.Path, write.Body);
            await ProblemAsync(response, HttpStatusCode.Forbidden, "forbidden");
        }
        using var selfDeactivate = await SendAsync(
            await TokenAsync(owner),
            HttpMethod.Post,
            $"/api/v1/users/{owner}/deactivate",
            new { AccessVersion = await access.GetAccessVersionAsync(owner), Reason = "Self" }
        );
        await ProblemAsync(selfDeactivate, HttpStatusCode.Forbidden, "forbidden");
        using var anonymous = await _client.GetAsync($"/api/v1/users/{owner}");
        anonymous.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task InactivePermissionDefinitionShouldNotCreateAnActiveUnreadableStaffAccount()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = Property.Create("INACTIVE-READ", "Inactive read");
        await TestApp.AddAsync(property);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<ApplicationDbContext>();
        var permission = await context.PermissionDefinitions.SingleAsync(item =>
            item.Key == Capabilities.PropertyRead
        );
        permission.IsActive = false;
        await context.SaveChangesAsync();
        var role = (
            await services
                .GetRequiredService<RoleManager<ApplicationRole>>()
                .FindByNameAsync(Roles.Manager)
        )!;
        (
            await new UserAccountTestClient(services).CreateAccountAsync(
                owner,
                new(
                    new("unreadable@example.com", "Unreadable"),
                    new(Password),
                    new(false, [new(property.Id, role.Id, [Capabilities.PropertyRead])]),
                    "Onboarding"
                )
            )
        ).Error.Kind.ShouldBe(ApplicationErrorKind.Validation);
        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (
            await db.Users.AnyAsync(user => user.UserName == "unreadable@example.com")
        ).ShouldBeFalse();
        (await db.UserPropertyScopes.AnyAsync()).ShouldBeFalse();
        (await db.UserPropertyGrants.AnyAsync()).ShouldBeFalse();
    }

    [Test]
    public async Task PasswordChangeAndResetShouldRevokeOldTokensAndRetainInactiveStatus()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var target = await CreateAsync(owner, OwnerRequest("password@example.com"));
        var tokens = await TokensAsync(target.Id);
        using var mismatch = await SendAsync(
            tokens.Access,
            HttpMethod.Post,
            "/api/v1/users/change-password",
            new
            {
                target.AccessVersion,
                CurrentPassword = "WrongSecretMarker",
                NewPassword,
            }
        );
        await ProblemAsync(mismatch, HttpStatusCode.BadRequest, "validation_failed");
        (await ReadAccountAsync(owner, target.Id)).AccessVersion.ShouldBe(target.AccessVersion);
        using var change = await SendAsync(
            tokens.Access,
            HttpMethod.Post,
            "/api/v1/users/change-password",
            new
            {
                target.AccessVersion,
                CurrentPassword = Password,
                NewPassword,
            }
        );
        change.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await AssertTokensRevokedAsync(tokens);
        using (var verify = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var manager = verify.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = (await manager.FindByIdAsync(target.Id.ToString()))!;
            (await manager.CheckPasswordAsync(user, NewPassword)).ShouldBeTrue();
            (await manager.CheckPasswordAsync(user, Password)).ShouldBeFalse();
        }
        target = await ReadAccountAsync(owner, target.Id);
        var newerTokens = await TokensAsync(target.Id);
        using var reset = await SendAsync(
            await TokenAsync(owner),
            HttpMethod.Post,
            $"/api/v1/users/{target.Id}/reset-password",
            new
            {
                target.AccessVersion,
                NewPassword = Password,
                Reason = "Recovery",
            }
        );
        target = await ReadAsync<UserAccountDto>(reset);
        await AssertTokensRevokedAsync(newerTokens);
        target = await StatusAsync(owner, target, false);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var accounts = new UserAccountTestClient(scope.ServiceProvider);
        var inactiveReset = await accounts.ResetPasswordAsync(
            owner,
            new(target.Id, target.AccessVersion, NewPassword, "Inactive recovery")
        );
        inactiveReset.Value.IsActive.ShouldBeFalse();
        var ownerAccount = await accounts.GetAccountAsync(owner, owner);
        (
            await accounts.ResetPasswordAsync(
                owner,
                new(owner, ownerAccount.Value.AccessVersion, NewPassword, "Self reset")
            )
        ).Error.Kind.ShouldBe(ApplicationErrorKind.Forbidden);
        var audits = await scope
            .ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .AuditEvents.Where(item => item.ResourceId == target.Id)
            .ToListAsync();
        var auditJson = JsonSerializer.Serialize(audits);
        auditJson.ShouldNotContain(Password);
        auditJson.ShouldNotContain(NewPassword);
        auditJson.ShouldNotContain("WrongSecretMarker");
        audits.ShouldContain(item =>
            item.Action == AuditAction.ChangeUserPassword
            && item.Outcome == AuditOutcome.Denied
            && item.ReasonCode == AuditReasonCode.UserCredentialRejected
        );
        audits.ShouldContain(item =>
            item.Action == AuditAction.ResetUserPassword && item.Outcome == AuditOutcome.Succeeded
        );
    }

    [Test]
    public async Task InvalidCredentialsAndMalformedAccessShouldNeverCreatePartialAccounts()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var request = OwnerRequest("invalid@example.com");
        var invalid = new[]
        {
            request with
            {
                Credentials = new("weak"),
            },
            request with
            {
                Profile = null!,
            },
            request with
            {
                Credentials = null!,
            },
            request with
            {
                Access = null!,
            },
            request with
            {
                Access = new(false, []),
            },
            request with
            {
                Access = new(true, null!),
            },
            request with
            {
                Access = new(false, [null!]),
            },
            request with
            {
                Reason = "",
            },
        };
        foreach (var command in invalid)
        {
            using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
            (
                await new UserAccountTestClient(scope.ServiceProvider).CreateAccountAsync(
                    owner,
                    command
                )
            ).Error.Kind.ShouldBe(ApplicationErrorKind.Validation);
        }
        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await db.Users.CountAsync()).ShouldBe(1);
        (
            await db.AuditEvents.AnyAsync(item =>
                item.Action == AuditAction.CreateUser && item.Outcome == AuditOutcome.Succeeded
            )
        ).ShouldBeFalse();
    }

    [TestCase("create")]
    [TestCase("create-staff")]
    [TestCase("profile")]
    [TestCase("deactivate")]
    [TestCase("reactivate")]
    [TestCase("reset")]
    [TestCase("change")]
    public async Task RequiredAuditFailureShouldRollbackEveryAccountMutation(string operation)
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var target = await CreateAsync(owner, OwnerRequest("rollback@example.com"));
        if (operation == "reactivate")
        {
            target = await StatusAsync(owner, target, false);
        }
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        var manager = services.GetRequiredService<UserManager<ApplicationUser>>();
        var before = (await manager.FindByIdAsync(target.Id.ToString()))!;
        var stamp = before.SecurityStamp;
        var hash = before.PasswordHash;
        var audit = new Mock<IAuditService>();
        audit
            .Setup(item => item.StageSucceeded(It.IsAny<AuditEventDraft>()))
            .Throws(new InvalidOperationException("Injected audit failure"));
        ((TestAuditService)services.GetRequiredService<IAuditService>()).Override = audit.Object;
        var accounts = new UserAccountTestClient(services);
        var createRequest = OwnerRequest("must-rollback@example.com");
        if (operation == "create-staff")
        {
            var property = Property.Create("ROLLBACK", "Rollback");
            await TestApp.AddAsync(property);
            var role = (
                await services
                    .GetRequiredService<RoleManager<ApplicationRole>>()
                    .FindByNameAsync(Roles.Manager)
            )!;
            createRequest = createRequest with
            {
                Access = new(false, [new(property.Id, role.Id, [Capabilities.AuditRead])]),
            };
        }
        Func<Task> action = operation switch
        {
            "create" or "create-staff" => () => accounts.CreateAccountAsync(owner, createRequest),
            "profile" => () =>
                accounts.UpdateAccountAsync(
                    owner,
                    new(target.Id, target.AccessVersion, "Changed", "Correction")
                ),
            "deactivate" or "reactivate" => () =>
                accounts.SetAccountStatusAsync(
                    owner,
                    new(target.Id, target.AccessVersion, operation == "reactivate", "Status")
                ),
            "reset" => () =>
                accounts.ResetPasswordAsync(
                    owner,
                    new(target.Id, target.AccessVersion, NewPassword, "Recovery")
                ),
            _ => () =>
                accounts.ChangePasswordAsync(
                    target.Id,
                    new(target.AccessVersion, Password, NewPassword)
                ),
        };
        await Should.ThrowAsync<InvalidOperationException>(action);
        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await db.Users.SingleAsync(user => user.Id == target.Id);
        persisted.AccessVersion.ShouldBe(target.AccessVersion);
        persisted.SecurityStamp.ShouldBe(stamp);
        persisted.PasswordHash.ShouldBe(hash);
        persisted.DisplayName.ShouldBe(target.DisplayName);
        persisted.IsActive.ShouldBe(target.IsActive);
        (
            await db.Users.AnyAsync(user => user.UserName == "must-rollback@example.com")
        ).ShouldBeFalse();
        if (operation == "create-staff")
        {
            (await db.UserPropertyScopes.AnyAsync()).ShouldBeFalse();
            (await db.UserPropertyGrants.AnyAsync()).ShouldBeFalse();
        }
    }

    [TestCase("profile")]
    [TestCase("status")]
    [TestCase("reset")]
    [TestCase("change")]
    public async Task IdentityUpdateFailureShouldRollbackProfileCredentialsAndSessionInvalidation(
        string operation
    )
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var target = await CreateAsync(owner, OwnerRequest("identity-failure@example.com"));
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        var manager = services.GetRequiredService<UserManager<ApplicationUser>>();
        var before = (await manager.FindByIdAsync(target.Id.ToString()))!;
        var stamp = before.SecurityStamp;
        var hash = before.PasswordHash;
        manager.UserValidators.Add(new RejectingAccountValidator());
        var accounts = new UserAccountTestClient(services);
        Func<Task<IApplicationResult>> action = operation switch
        {
            "profile" => async () =>
                await accounts.UpdateAccountAsync(
                    owner,
                    new(target.Id, target.AccessVersion, "Changed", "Correction")
                ),
            "status" => async () =>
                await accounts.SetAccountStatusAsync(
                    owner,
                    new(target.Id, target.AccessVersion, false, "Departure")
                ),
            "reset" => async () =>
                await accounts.ResetPasswordAsync(
                    owner,
                    new(target.Id, target.AccessVersion, NewPassword, "Recovery")
                ),
            _ => async () =>
                await accounts.ChangePasswordAsync(
                    target.Id,
                    new(target.AccessVersion, Password, NewPassword)
                ),
        };
        (await action()).Error.Kind.ShouldBe(ApplicationErrorKind.Validation);
        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await db.Users.SingleAsync(user => user.Id == target.Id);
        persisted.AccessVersion.ShouldBe(target.AccessVersion);
        persisted.SecurityStamp.ShouldBe(stamp);
        persisted.PasswordHash.ShouldBe(hash);
        persisted.DisplayName.ShouldBe(target.DisplayName);
        persisted.IsActive.ShouldBeTrue();
        (
            await db.AuditEvents.CountAsync(item =>
                item.ResourceId == target.Id && item.Outcome == AuditOutcome.Succeeded
            )
        ).ShouldBe(1);
        (
            await db.AuditEvents.SingleAsync(item =>
                item.ResourceId == target.Id && item.Outcome == AuditOutcome.Denied
            )
        ).ReasonCode.ShouldBe(AuditReasonCode.UserIdentityRejected);
    }

    [Test]
    public async Task NormalizedDuplicateRaceShouldHaveOneWinnerAndStableConflict()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var results = await Task.WhenAll(
            AttemptCreateAsync(owner, "Race@example.com"),
            AttemptCreateAsync(owner, " race@EXAMPLE.com ")
        );
        results.Count(success => success).ShouldBe(1);
        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        (
            await verify
                .ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .Users.CountAsync(user => user.NormalizedUserName == "RACE@EXAMPLE.COM")
        ).ShouldBe(1);
    }

    [TestCase("profile")]
    [TestCase("reset")]
    [TestCase("status")]
    public async Task ConcurrentAccountAndAccessWritesShouldHaveOneWinner(string operation)
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var target = await CreateAsync(owner, OwnerRequest("revision@example.com"));
        // An access write that changes nothing keeps the revision, so this one makes a change.
        var property = await CapabilityAuthorizationTests.PropertyAsync("REVISION-RACE");
        Guid managerId;
        using (var setup = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            managerId = await setup
                .ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .Roles.Where(role => role.Name == Roles.Manager)
                .Select(role => role.Id)
                .SingleAsync();
        }
        async Task<bool> MutateAsync(bool accessWrite)
        {
            using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
            var services = scope.ServiceProvider;
            if (accessWrite)
            {
                var outcome = await services
                    .GetRequiredService<IAccessService>()
                    .SetUserAccessAsync(
                        owner,
                        target.Id,
                        target.AccessVersion,
                        false,
                        [new(property, managerId, [])]
                    );
                if (outcome.IsFailure)
                {
                    outcome.Error.Kind.ShouldBe(ApplicationErrorKind.Concurrency);
                }

                return outcome.IsSuccess;
            }
            var accounts = new UserAccountTestClient(services);
            var result = operation switch
            {
                "profile" => await accounts.UpdateAccountAsync(
                    owner,
                    new(target.Id, target.AccessVersion, "Changed", "Correction")
                ),
                "reset" => await accounts.ResetPasswordAsync(
                    owner,
                    new(target.Id, target.AccessVersion, NewPassword, "Recovery")
                ),
                _ => await accounts.SetAccountStatusAsync(
                    owner,
                    new(target.Id, target.AccessVersion, false, "Departure")
                ),
            };
            if (result.IsFailure)
            {
                result.Error.Kind.ShouldBe(ApplicationErrorKind.Concurrency);
            }

            return result.IsSuccess;
        }
        var results = await Task.WhenAll(MutateAsync(false), MutateAsync(true));
        results.Count(success => success).ShouldBe(1);
    }

    [Test]
    public async Task MalformedHttpInputShouldReturnFieldErrorsWithoutWritesOrDeniedAudit()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var target = await CreateAsync(owner, OwnerRequest("validation@example.com"));
        var token = await TokenAsync(owner);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var usersBefore = await db.Users.CountAsync();
        var auditsBefore = await db.AuditEvents.CountAsync();
        var requests = new (string Path, HttpMethod Method, object Body, string[] Fields)[]
        {
            (
                "/api/v1/users",
                HttpMethod.Post,
                OwnerRequest("malformed@example.com") with
                {
                    Profile = null!,
                    Credentials = null!,
                    Reason = "",
                },
                ["profile", "credentials", "reason"]
            ),
            (
                $"/api/v1/users/{target.Id}",
                HttpMethod.Put,
                new
                {
                    target.AccessVersion,
                    DisplayName = "",
                    Reason = "",
                },
                ["displayName", "reason"]
            ),
            (
                $"/api/v1/users/{target.Id}/deactivate",
                HttpMethod.Post,
                new { target.AccessVersion, Reason = "" },
                ["reason"]
            ),
            (
                $"/api/v1/users/{target.Id}/reset-password",
                HttpMethod.Post,
                new
                {
                    target.AccessVersion,
                    NewPassword = "",
                    Reason = "",
                },
                ["newPassword", "reason"]
            ),
            (
                "/api/v1/users/change-password",
                HttpMethod.Post,
                new
                {
                    AccessVersion = Guid.NewGuid(),
                    CurrentPassword = "",
                    NewPassword = "",
                },
                ["currentPassword", "newPassword"]
            ),
        };
        foreach (var request in requests)
        {
            using var response = await SendAsync(token, request.Method, request.Path, request.Body);
            await ProblemAsync(response, HttpStatusCode.BadRequest, "validation_failed");
            using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            foreach (var field in request.Fields)
            {
                problem
                    .RootElement.GetProperty("errors")
                    .TryGetProperty(field, out _)
                    .ShouldBeTrue();
            }
        }
        (await db.Users.CountAsync()).ShouldBe(usersBefore);
        (await db.AuditEvents.CountAsync()).ShouldBe(auditsBefore);
        var unchanged = await db.Users.AsNoTracking().SingleAsync(user => user.Id == target.Id);
        unchanged.AccessVersion.ShouldBe(target.AccessVersion);
        unchanged.DisplayName.ShouldBe(target.DisplayName);
        unchanged.IsActive.ShouldBeTrue();
    }

    [Test]
    public async Task BusinessRejectionsShouldKeepDuplicateAndConcurrencyAuditReasons()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var target = await CreateAsync(owner, OwnerRequest("denial@example.com"));
        var token = await TokenAsync(owner);
        using var duplicate = await SendAsync(
            token,
            HttpMethod.Post,
            "/api/v1/users",
            OwnerRequest(" DENIAL@example.com ")
        );
        await ProblemAsync(duplicate, HttpStatusCode.Conflict, "duplicate_resource");
        using var stale = await SendAsync(
            token,
            HttpMethod.Put,
            $"/api/v1/users/{target.Id}",
            new
            {
                AccessVersion = Guid.NewGuid(),
                DisplayName = "Changed",
                Reason = "Stale view",
            }
        );
        await ProblemAsync(stale, HttpStatusCode.Conflict, "concurrency_conflict");
        using var staleProblem = JsonDocument.Parse(await stale.Content.ReadAsStringAsync());
        staleProblem.RootElement.TryGetProperty("currentVersion", out _).ShouldBeFalse();
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var denied = await scope
            .ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .AuditEvents.Where(item => item.Outcome == AuditOutcome.Denied)
            .ToListAsync();
        denied.ShouldContain(item =>
            item.Action == AuditAction.CreateUser
            && item.ReasonCode == AuditReasonCode.UserDuplicateLogin
        );
        denied.ShouldContain(item =>
            item.ResourceId == target.Id
            && item.ReasonCode == AuditReasonCode.UserConcurrencyConflict
        );
    }

    [Test]
    public async Task OpenApiShouldDescribeSevenNewOperationsAndCredentialSeparation()
    {
        using var response = await _client.GetAsync("/openapi/v1.json");
        using var api = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var paths = api.RootElement.GetProperty("paths");
        foreach (
            var (path, verb) in new[]
            {
                ("/api/v1/users", "post"),
                ("/api/v1/users/{userId}", "get"),
                ("/api/v1/users/{userId}", "put"),
                ("/api/v1/users/{userId}/deactivate", "post"),
                ("/api/v1/users/{userId}/reactivate", "post"),
                ("/api/v1/users/{userId}/reset-password", "post"),
                ("/api/v1/users/change-password", "post"),
            }
        )
        {
            var operation = paths.GetProperty(path).GetProperty(verb);
            operation.GetProperty("responses").TryGetProperty("401", out _).ShouldBeTrue();
            operation.GetProperty("responses").TryGetProperty("409", out _).ShouldBeTrue();
            operation.TryGetProperty("security", out _).ShouldBeTrue();
        }
        paths
            .GetProperty("/api/v1/users")
            .GetProperty("post")
            .GetProperty("responses")
            .TryGetProperty("201", out _)
            .ShouldBeTrue();
        paths
            .GetProperty("/api/v1/users/change-password")
            .GetProperty("post")
            .GetProperty("responses")
            .TryGetProperty("204", out _)
            .ShouldBeTrue();
        var schemas = api.RootElement.GetProperty("components").GetProperty("schemas");
        schemas
            .GetProperty("CreateUserAccountRequest")
            .GetProperty("properties")
            .EnumerateObject()
            .Select(property => property.Name)
            .ShouldBe(["profile", "credentials", "access", "reason"], ignoreOrder: true);
        var schema = schemas.GetProperty("UserAccountResponse").GetProperty("properties");
        schema.TryGetProperty("loginIdentifier", out _).ShouldBeTrue();
        schema.TryGetProperty("password", out _).ShouldBeFalse();
        schema.TryGetProperty("securityStamp", out _).ShouldBeFalse();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task ReturnedRejectionAfterCredentialAndAuditSavesShouldRollbackEvenIfDeniedWriteFails(
        bool denyWriteFails
    )
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var target = await CreateAsync(owner, OwnerRequest("result-rollback@example.com"));
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var store = services.GetRequiredService<IUserAccountStore>();
        var identity = services.GetRequiredService<IIdentityService>();
        var before = await db.Users.AsNoTracking().SingleAsync(user => user.Id == target.Id);
        var audit = services.GetRequiredService<IAuditService>();
        var fault = new InvalidOperationException("Injected independent denied-write failure.");
        if (denyWriteFails)
        {
            var rejectingAudit = new Mock<IAuditService>();
            rejectingAudit
                .Setup(service => service.StageSucceeded(It.IsAny<AuditEventDraft>()))
                .Callback<AuditEventDraft>(audit.StageSucceeded);
            rejectingAudit
                .Setup(service =>
                    service.WriteDeniedAsync(
                        It.IsAny<AuditEventDraft>(),
                        It.IsAny<CancellationToken>()
                    )
                )
                .ThrowsAsync(fault);
            audit = rejectingAudit.Object;
        }
        var runner = new UserAccountMutationRunner(
            store,
            services.GetRequiredService<IAccessService>(),
            services.GetRequiredService<IDatabaseExceptionClassifier>(),
            new MutationExecutor(
                db,
                services.GetRequiredService<IDatabaseExceptionClassifier>(),
                audit
            )
        );
        var operation = UserAuditDefinitions.For(AuditAction.ResetUserPassword);
        Task<Result> RunAsync() =>
            runner.RunAsync(
                owner,
                target.Id,
                operation,
                false,
                async actor =>
                {
                    var account = (await store.GetAsync(target.Id, CancellationToken.None))!;
                    (
                        await store.UpdateAsync(
                            account with
                            {
                                AccessVersion = Guid.NewGuid(),
                            },
                            account.AccessVersion,
                            CancellationToken.None
                        )
                    ).IsSuccess.ShouldBeTrue();
                    (
                        await identity.ResetPasswordAsync(
                            target.Id,
                            NewPassword,
                            CancellationToken.None
                        )
                    ).IsSuccess.ShouldBeTrue();
                    audit.StageSucceeded(
                        UserAuditEvents.Succeeded(actor, operation, target.Id, "Recovery", [])
                    );
                    await db.SaveChangesAsync();
                    return Result.Failure(UserAccountErrors.Concurrency());
                },
                CancellationToken.None
            );
        if (denyWriteFails)
        {
            (await Should.ThrowAsync<InvalidOperationException>(RunAsync)).ShouldBeSameAs(fault);
        }
        else
        {
            (await RunAsync()).Error.Kind.ShouldBe(ApplicationErrorKind.Concurrency);
        }

        db.Database.CurrentTransaction.ShouldBeNull();
        db.ChangeTracker.Entries().ShouldBeEmpty();
        (await db.SaveChangesAsync()).ShouldBe(0);
        var persisted = await db.Users.AsNoTracking().SingleAsync(user => user.Id == target.Id);
        persisted.AccessVersion.ShouldBe(before.AccessVersion);
        persisted.PasswordHash.ShouldBe(before.PasswordHash);
        persisted.SecurityStamp.ShouldBe(before.SecurityStamp);
        (
            await db.AuditEvents.CountAsync(item =>
                item.ResourceId == target.Id && item.Outcome == AuditOutcome.Succeeded
            )
        ).ShouldBe(1);
        (
            await db.AuditEvents.CountAsync(item =>
                item.ResourceId == target.Id && item.Outcome == AuditOutcome.Denied
            )
        ).ShouldBe(denyWriteFails ? 0 : 1);
    }

    private static CreateUserAccountCommand OwnerRequest(string login) =>
        new(new(login, "  Nguyễn Bình  "), new(Password), new(true, []), "Onboarding");

    private static async Task<UserAccountDto> CreateAsync(
        Guid owner,
        CreateUserAccountCommand request
    )
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        return (
            await new UserAccountTestClient(scope.ServiceProvider).CreateAccountAsync(
                owner,
                request
            )
        ).Value;
    }

    private static async Task<UserAccountDto> ReadAccountAsync(Guid owner, Guid userId)
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        return (
            await new UserAccountTestClient(scope.ServiceProvider).GetAccountAsync(owner, userId)
        ).Value;
    }

    private static async Task<UserAccountDto> StatusAsync(
        Guid owner,
        UserAccountDto target,
        bool active
    )
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        return (
            await new UserAccountTestClient(scope.ServiceProvider).SetAccountStatusAsync(
                owner,
                new(target.Id, target.AccessVersion, active, "Lifecycle administration")
            )
        ).Value;
    }

    private static async Task<bool> AttemptCreateAsync(Guid owner, string login)
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var result = await new UserAccountTestClient(scope.ServiceProvider).CreateAccountAsync(
            owner,
            OwnerRequest(login)
        );
        if (result.IsFailure)
        {
            result.Error.Kind.ShouldBe(ApplicationErrorKind.Duplicate);
        }

        return result.IsSuccess;
    }

    private static async Task ProblemAsync(
        HttpResponseMessage response,
        HttpStatusCode status,
        string code
    )
    {
        response.StatusCode.ShouldBe(status, await response.Content.ReadAsStringAsync());
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        json.RootElement.GetProperty("code").GetString().ShouldBe(code);
    }

    private static async Task<(string Access, string Refresh)> TokensAsync(Guid userId)
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        var user = (
            await services
                .GetRequiredService<UserManager<ApplicationUser>>()
                .FindByIdAsync(userId.ToString())
        )!;
        var principal = await services
            .GetRequiredService<SignInManager<ApplicationUser>>()
            .CreateUserPrincipalAsync(user);
        var options = services
            .GetRequiredService<IOptionsMonitor<BearerTokenOptions>>()
            .Get(IdentityConstants.BearerScheme);
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        var access = options.BearerTokenProtector.Protect(
            new AuthenticationTicket(
                principal,
                new AuthenticationProperties
                {
                    ExpiresUtc = now.Add(options.BearerTokenExpiration),
                },
                IdentityConstants.BearerScheme
            )
        );
        var refresh = options.RefreshTokenProtector.Protect(
            new AuthenticationTicket(
                principal,
                new AuthenticationProperties
                {
                    ExpiresUtc = now.Add(options.RefreshTokenExpiration),
                },
                IdentityConstants.BearerScheme
            )
        );
        return (access, refresh);
    }

    private async Task AssertTokensRevokedAsync((string Access, string Refresh) tokens)
    {
        using var me = await SendAsync(tokens.Access, HttpMethod.Get, "/api/v1/users/me");
        me.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using var refresh = await _client.PostAsJsonAsync(
            "/api/v1/users/refresh",
            new { RefreshToken = tokens.Refresh }
        );
        refresh.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private async Task<HttpResponseMessage> SendAsync(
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
        return await _client.SendAsync(request);
    }

    private sealed class RejectingAccountValidator : IUserValidator<ApplicationUser>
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
                        Description = "Injected identity failure",
                    }
                )
            );
    }
}
