using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Commands.CreateProperty;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using BHMS_Backend.Web.Contracts;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;

namespace BHMS_Backend.Application.FunctionalTests.Properties;

public class CreatePropertyTests : TestBase
{
    private const string ValidPassword = "CreatePropertyTesting1234!";

    [Test]
    public async Task AuthorizedGlobalOwnerShouldCreatePropertyWithVersionAndAtomicAudit()
    {
        var accessToken = await CreateUserAndAccessTokenAsync("property-owner@local", Roles.Owner);

        using var response = await SendCreateAsync(
            accessToken,
            new
            {
                Code = "  p-01  ",
                Name = "  Green House  ",
                Address = "   ",
                Description = "  Near the university  ",
            }
        );
        var result = await response.Content.ReadFromJsonAsync<PropertyResponse>();

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        result.ShouldNotBeNull();
        response.Headers.Location.ShouldBe(
            new Uri($"/api/v1/properties/{result.Id:D}", UriKind.Relative)
        );
        result.Id.Version.ShouldBe(7);
        result.Code.ShouldBe("p-01");
        result.Name.ShouldBe("Green House");
        result.Address.ShouldBeNull();
        result.Description.ShouldBe("Near the university");
        result.Status.ShouldBe("active");
        result.Version.ShouldBeGreaterThan(0u);

        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var property = await context.Properties.SingleAsync();
        var auditEvent = await context.AuditEvents.SingleAsync();

        property.Id.ShouldBe(result.Id);
        property.Code.Value.ShouldBe("p-01");
        property.Code.NormalizedValue.ShouldBe("P-01");
        property.Version.ShouldBe(result.Version);
        auditEvent.Action.ShouldBe(AuditAction.CreateProperty);
        auditEvent.ResourceType.ShouldBe(AuditResourceType.Property);
        auditEvent.ResourceId.ShouldBe(result.Id);
        auditEvent.PropertyId.ShouldBe(result.Id);
        auditEvent.Outcome.ShouldBe(AuditOutcome.Succeeded);
        auditEvent.ChangesJson.ShouldContain("p-01");
        auditEvent.ChangesJson.ShouldNotContain("Near the university");
    }

    [Test]
    public async Task SameIdempotencyKeyAndBodyShouldCreateOnceAndReplayTheOriginalResponse()
    {
        var accessToken = await CreateUserAndAccessTokenAsync("idem-replay@local", Roles.Owner);
        var request = new { Code = "IDEM-1", Name = "Replay House" };

        using var first = await SendCreateAsync(accessToken, request, "key-replay-1");
        using var second = await SendCreateAsync(accessToken, request, "key-replay-1");

        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        second.StatusCode.ShouldBe(HttpStatusCode.Created);
        second.Headers.Location.ShouldBe(first.Headers.Location);
        var original = await first.Content.ReadFromJsonAsync<PropertyResponse>();
        var replayed = await second.Content.ReadFromJsonAsync<PropertyResponse>();
        replayed.ShouldBe(original);

        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await context.Properties.CountAsync()).ShouldBe(1);
        (await context.AuditEvents.CountAsync()).ShouldBe(1);
        var record = await context.IdempotencyRecords.SingleAsync();
        record.ResponseBody.ShouldNotBeNull();
        record.ResponseBody.ShouldNotContain("key-replay-1");
        record.ReceiptExpiresAt.ShouldBe(record.CompletedAt!.Value.AddDays(30));
    }

    [Test]
    public async Task ConcurrentRequestsWithOneIdempotencyKeyShouldCreateOnce()
    {
        var accessToken = await CreateUserAndAccessTokenAsync("idem-race@local", Roles.Owner);
        var request = new { Code = "IDEM-RACE", Name = "Race House" };

        var responses = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => SendCreateAsync(accessToken, request, "key-race-1"))
        );

        responses.ShouldContain(response => response.StatusCode == HttpStatusCode.Created);
        responses.ShouldAllBe(response =>
            response.StatusCode == HttpStatusCode.Created
            || response.StatusCode == HttpStatusCode.Conflict
        );
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await context.Properties.CountAsync()).ShouldBe(1);
        (
            await context.AuditEvents.CountAsync(audit => audit.Outcome == AuditOutcome.Succeeded)
        ).ShouldBe(1);
        foreach (var response in responses)
        {
            response.Dispose();
        }
    }

    [Test]
    public async Task ReusedKeyWithDifferentBodyShouldConflictWithoutCreating()
    {
        var accessToken = await CreateUserAndAccessTokenAsync("idem-reuse@local", Roles.Owner);

        using var first = await SendCreateAsync(
            accessToken,
            new { Code = "IDEM-A", Name = "First" },
            "key-reuse-1"
        );
        using var second = await SendCreateAsync(
            accessToken,
            new { Code = "IDEM-B", Name = "Second" },
            "key-reuse-1"
        );

        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await second.Content.ReadAsStringAsync()).ShouldContain("concurrency_conflict");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await context.Properties.CountAsync()).ShouldBe(1);
    }

    [Test]
    public async Task FailedCreateShouldLeaveTheIdentityOpenForTheSameIntent()
    {
        var accessToken = await CreateUserAndAccessTokenAsync("idem-retry@local", Roles.Owner);
        var request = new { Code = "IDEM-DUP", Name = "Taken" };
        using (var taken = await SendCreateAsync(accessToken, request))
        {
            taken.StatusCode.ShouldBe(HttpStatusCode.Created);
        }

        using var failed = await SendCreateAsync(accessToken, request, "key-retry-1");
        using var retried = await SendCreateAsync(accessToken, request, "key-retry-1");

        failed.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await failed.Content.ReadAsStringAsync()).ShouldContain("duplicate");
        (await retried.Content.ReadAsStringAsync()).ShouldContain("duplicate");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await context.IdempotencyRecords.SingleAsync()).CompletedAt.ShouldBeNull();
    }

    [Test]
    public async Task ExpiredReceiptShouldReturnLifecycleConflictAndNeverCreateAgain()
    {
        var accessToken = await CreateUserAndAccessTokenAsync("idem-expired@local", Roles.Owner);
        var request = new { Code = "IDEM-EXP", Name = "Expired" };
        using (var first = await SendCreateAsync(accessToken, request, "key-expired-1"))
        {
            first.StatusCode.ShouldBe(HttpStatusCode.Created);
        }
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            await scope
                .ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .Database.ExecuteSqlRawAsync(
                    "UPDATE \"IdempotencyRecords\" SET \"ReceiptExpiresAt\" = now() - interval '1 second'"
                );
        }

        using var replay = await SendCreateAsync(accessToken, request, "key-expired-1");

        replay.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await replay.Content.ReadAsStringAsync()).ShouldContain("lifecycle_conflict");
        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await context.Properties.CountAsync()).ShouldBe(1);
    }

    [TestCase(0, "concurrency_conflict")]
    [TestCase(5, "lifecycle_conflict")]
    public async Task CompletedCreateWithoutReceiptShouldStopAskingForRetriesAfterTheGracePeriod(
        int minutesAgo,
        string expectedCode
    )
    {
        // The process stopped between the commit and the receipt write.
        var accessToken = await CreateUserAndAccessTokenAsync(
            $"idem-stuck-{minutesAgo}@local",
            Roles.Owner
        );
        var request = new { Code = $"IDEM-STUCK-{minutesAgo}", Name = "Stuck" };
        using (var first = await SendCreateAsync(accessToken, request, "key-stuck-1"))
        {
            first.StatusCode.ShouldBe(HttpStatusCode.Created);
        }
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            await scope
                .ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .Database.ExecuteSqlInterpolatedAsync(
                    $"""
                    UPDATE "IdempotencyRecords" SET "ResponseBody" = NULL, "ResponseStatus" = NULL,
                        "ReceiptExpiresAt" = NULL, "CompletedAt" = now() - make_interval(mins => {minutesAgo})
                    """
                );
        }

        using var replay = await SendCreateAsync(accessToken, request, "key-stuck-1");

        replay.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await replay.Content.ReadAsStringAsync()).ShouldContain(expectedCode);
        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        (
            await verify
                .ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .Properties.CountAsync(property => property.Code.Value == request.Code)
        ).ShouldBe(1);
    }

    [TestCase("has space")]
    [TestCase("x129")]
    public async Task InvalidIdempotencyKeyShouldBeRejected(string key)
    {
        key = key == "x129" ? new string('x', 129) : key;
        var accessToken = await CreateUserAndAccessTokenAsync("idem-invalid@local", Roles.Owner);

        using var response = await SendCreateAsync(
            accessToken,
            new { Code = "IDEM-BAD", Name = "Bad" },
            key
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await context.Properties.CountAsync()).ShouldBe(0);
    }

    [Test]
    public async Task InvalidFieldsShouldReturnValidationErrorsAndCreateNothing()
    {
        var accessToken = await CreateUserAndAccessTokenAsync(
            "validation-owner@local",
            Roles.Owner
        );

        using var response = await SendCreateAsync(
            accessToken,
            new
            {
                Code = "P\n01",
                Name = "   ",
                Address = new string('A', Property.AddressMaxLength + 1),
                Description = new string('D', Property.DescriptionMaxLength + 1),
            }
        );
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        problem.RootElement.GetProperty("code").GetString().ShouldBe("validation_failed");
        var errors = problem.RootElement.GetProperty("errors");
        errors.TryGetProperty("code", out _).ShouldBeTrue();
        errors.TryGetProperty("name", out _).ShouldBeTrue();
        errors.TryGetProperty("address", out _).ShouldBeTrue();
        errors.TryGetProperty("description", out _).ShouldBeTrue();

        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await context.Properties.AnyAsync()).ShouldBeFalse();
        (await context.AuditEvents.AnyAsync()).ShouldBeFalse();
    }

    [Test]
    public async Task MissingCapabilityShouldReturnForbiddenAndWriteSafeDeniedAudit()
    {
        const string submittedName = "sensitive-name-not-for-denied-audit";
        var accessToken = await CreateUserAndAccessTokenAsync(
            "property-manager@local",
            Roles.Manager
        );

        using var response = await SendCreateAsync(
            accessToken,
            new
            {
                Code = "P-02",
                Name = submittedName,
                Address = "sensitive-address-not-for-denied-audit",
                Description = "sensitive-description-not-for-denied-audit",
            }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var auditEvent = await context.AuditEvents.SingleAsync();

        (await context.Properties.AnyAsync()).ShouldBeFalse();
        auditEvent.Action.ShouldBe(AuditAction.CreateProperty);
        auditEvent.Outcome.ShouldBe(AuditOutcome.Denied);
        auditEvent.ReasonCode.ShouldBe(AuditReasonCode.MissingCapability);
        auditEvent.PropertyId.ShouldBeNull();
        auditEvent.ChangesJson.ShouldBe("[]");
        auditEvent.ChangesJson.ShouldNotContain(submittedName);
    }

    [Test]
    public async Task NonGlobalCreatorShouldReturnForbiddenAndWriteSafeDeniedAudit()
    {
        var accessToken = await CreateNonGlobalCreatorAndAccessTokenAsync();

        using var response = await SendCreateAsync(
            accessToken,
            new
            {
                Code = "P-03",
                Name = "Not globally authorized",
                Address = (string?)null,
                Description = (string?)null,
            }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var auditEvent = await context.AuditEvents.SingleAsync();

        (await context.Properties.AnyAsync()).ShouldBeFalse();
        auditEvent.Outcome.ShouldBe(AuditOutcome.Denied);
        auditEvent.ReasonCode.ShouldBe(AuditReasonCode.MissingCapability);
        auditEvent.ResourceId.ShouldBeNull();
        auditEvent.PropertyId.ShouldBeNull();
        auditEvent.ChangesJson.ShouldBe("[]");
    }

    [Test]
    public async Task ConcurrentNormalizedDuplicateShouldCreateOnePropertyAndReturnStableConflict()
    {
        var accessToken = await CreateUserAndAccessTokenAsync("duplicate-owner@local", Roles.Owner);

        var responses = await Task.WhenAll(
            SendCreateAsync(
                accessToken,
                new
                {
                    Code = " P-04 ",
                    Name = "First",
                    Address = (string?)null,
                    Description = (string?)null,
                }
            ),
            SendCreateAsync(
                accessToken,
                new
                {
                    Code = "p-04",
                    Name = "Second",
                    Address = (string?)null,
                    Description = (string?)null,
                }
            )
        );

        try
        {
            responses.Count(response => response.StatusCode == HttpStatusCode.Created).ShouldBe(1);
            var conflict = responses.Single(response =>
                response.StatusCode == HttpStatusCode.Conflict
            );
            using var problem = JsonDocument.Parse(await conflict.Content.ReadAsStringAsync());
            problem.RootElement.GetProperty("code").GetString().ShouldBe("duplicate_resource");

            using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            (await context.Properties.CountAsync()).ShouldBe(1);
            (
                await context.AuditEvents.CountAsync(audit =>
                    audit.Action == AuditAction.CreateProperty
                    && audit.Outcome == AuditOutcome.Succeeded
                )
            ).ShouldBe(1);
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    [Test]
    public async Task AuditFailureShouldRollbackProperty()
    {
        var actorId = await TestApp.RunAsOwnerAsync();

        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var handler = new CreatePropertyCommandHandler(
                scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(),
                scope.ServiceProvider.GetRequiredService<IUser>(),
                scope.ServiceProvider.GetRequiredService<IAccessService>(),
                new RejectingAuditService(),
                scope.ServiceProvider.GetRequiredService<IDatabaseExceptionClassifier>(),
                scope.ServiceProvider.GetRequiredService<IMapper>(),
                new MutationExecutor(
                    scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(),
                    scope.ServiceProvider.GetRequiredService<IDatabaseExceptionClassifier>(),
                    new RejectingAuditService()
                )
            );

            await Should.ThrowAsync<InvalidOperationException>(() =>
                handler.Handle(
                    new CreatePropertyCommand("P-05", "Rollback", null, null),
                    CancellationToken.None
                )
            );
        }

        using var verificationScope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = verificationScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await context.Properties.AnyAsync()).ShouldBeFalse();
        (await context.AuditEvents.AnyAsync(audit => audit.ActorId == actorId)).ShouldBeFalse();
    }

    [Test]
    public async Task PostgreSqlShouldExposeNamedConstraintsAndXminVersion()
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var connection = (NpgsqlConnection)context.Database.GetDbConnection();
        await connection.OpenAsync();

        await using var command = new NpgsqlCommand(
            """
            SELECT constraint_name
            FROM information_schema.table_constraints
            WHERE table_schema = 'public' AND table_name = 'Properties'
            UNION ALL
            SELECT indexname
            FROM pg_indexes
            WHERE schemaname = 'public' AND tablename = 'Properties';
            """,
            connection
        );
        await using var reader = await command.ExecuteReaderAsync();
        var names = new List<string>();
        while (await reader.ReadAsync())
        {
            names.Add(reader.GetString(0));
        }

        names.ShouldContain("CK_Properties_Status");
        names.ShouldContain("CK_Properties_Code_NotBlank");
        names.ShouldContain("CK_Properties_Name_NotBlank");
        names.ShouldContain("UX_Properties_NormalizedCode");
        context
            .Model.FindEntityType(typeof(Property))!
            .FindProperty(nameof(Property.Version))!
            .IsConcurrencyToken.ShouldBeTrue();
    }

    [Test]
    public async Task OpenApiShouldExposeOnlyTheLockedRequestAndResponseShape()
    {
        using var response = await FunctionalTestSetup.Client.GetAsync("/openapi/v1.json");
        var json = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(json);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        json.ShouldContain("/api/v1/properties");
        json.ShouldContain("/api/v1/properties/{propertyId}");
        json.ShouldContain("/api/v1/properties/{propertyId}/deactivate");
        json.ShouldContain("/api/v1/properties/{propertyId}/reactivate");
        json.ShouldContain("CreatePropertyRequest");
        json.ShouldContain("PropertyResponse");
        json.ShouldContain("UpdatePropertyRequest");
        json.ShouldContain("PropertyLifecycleRequest");
        json.ShouldNotContain("/api/v1/users/{userId}/property-scope");
        json.ShouldNotContain("SetUserPropertyScopesRequest");
        json.ShouldNotContain("auditAction", Case.Insensitive);
        json.ShouldNotContain("normalizedCode", Case.Insensitive);
        document
            .RootElement.GetProperty("paths")
            .GetProperty("/api/v1/properties/{propertyId}")
            .TryGetProperty("delete", out _)
            .ShouldBeFalse();
    }

    private static async Task<string> CreateUserAndAccessTokenAsync(string email, string role)
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        await scope
            .ServiceProvider.GetRequiredService<ApplicationDbContextInitialiser>()
            .TrySeedAsync();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            IsActive = true,
        };
        (await userManager.CreateAsync(user, ValidPassword)).Succeeded.ShouldBeTrue();
        (await userManager.AddToRoleAsync(user, role)).Succeeded.ShouldBeTrue();

        return await IssueAccessTokenAsync(scope, user);
    }

    private static async Task<string> CreateNonGlobalCreatorAndAccessTokenAsync()
    {
        const string email = "non-global-creator@local";
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        await scope
            .ServiceProvider.GetRequiredService<ApplicationDbContextInitialiser>()
            .TrySeedAsync();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();
        var role = new ApplicationRole
        {
            Name = "PropertyCreator",
            IsActive = false,
            IsDefault = false,
            IsProtected = false,
        };
        (await roleManager.CreateAsync(role)).Succeeded.ShouldBeTrue();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        context.RolePermissions.Add(
            new RolePermission
            {
                RoleId = role.Id,
                PermissionKey = Capabilities.PropertyCreate,
                IsActive = true,
            }
        );
        await context.SaveChangesAsync();
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE \"AspNetRoles\" SET \"IsActive\" = TRUE WHERE \"Id\" = {role.Id}"
        );

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            IsActive = true,
        };
        (await userManager.CreateAsync(user, ValidPassword)).Succeeded.ShouldBeTrue();
        (await userManager.AddToRoleAsync(user, role.Name!)).Succeeded.ShouldBeTrue();

        return await IssueAccessTokenAsync(scope, user);
    }

    private static async Task<string> IssueAccessTokenAsync(
        IServiceScope scope,
        ApplicationUser user
    )
    {
        var principal = await scope
            .ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>()
            .CreateUserPrincipalAsync(user);
        var options = scope
            .ServiceProvider.GetRequiredService<IOptionsMonitor<BearerTokenOptions>>()
            .Get(IdentityConstants.BearerScheme);
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
        var ticket = new AuthenticationTicket(
            principal,
            new AuthenticationProperties
            {
                IssuedUtc = now,
                ExpiresUtc = now.Add(options.BearerTokenExpiration),
            },
            IdentityConstants.BearerScheme
        );

        return options.BearerTokenProtector.Protect(ticket);
    }

    private static Task<HttpResponseMessage> SendCreateAsync(
        string accessToken,
        object request,
        string? idempotencyKey = null
    )
    {
        var message = new HttpRequestMessage(HttpMethod.Post, "/api/v1/properties")
        {
            Content = JsonContent.Create(request),
        };
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        if (idempotencyKey is not null)
        {
            message.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
        }
        return FunctionalTestSetup.Client.SendAsync(message);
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
