using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.FunctionalTests.Properties;
using BHMS_Backend.Application.Tenants.Commands.CreateTenant;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using static BHMS_Backend.Application.FunctionalTests.Tenants.TenantTestSupport;

namespace BHMS_Backend.Application.FunctionalTests.Tenants;

/// <summary>Checkpoint 3.1: AC-MG02-010, AC-MG02-014, rate limits and log privacy.</summary>
public sealed class TenantReplayAndLimitTests : TestBase
{
    [Test]
    public async Task SameKeyAndBodyShouldCreateOnceEvenWhenSentConcurrently()
    {
        // AC-MG02-010
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("TEN-IDEM");
        var token = await StaffAsync(owner, "ten-idem@local", property, Roles.Manager);
        var body = new
        {
            fullName = "Trần Replay",
            identityDocument = new { type = "CCCD", number = "001" },
        };

        var responses = await Task.WhenAll(
            Enumerable
                .Range(0, 4)
                .Select(_ => CreateAsync(token, property.Id, body, "tenant-race-1"))
        );
        responses.ShouldContain(response => response.StatusCode == HttpStatusCode.Created);
        responses.ShouldAllBe(response =>
            response.StatusCode == HttpStatusCode.Created
            || response.StatusCode == HttpStatusCode.Conflict
        );
        using var replay = await CreateAsync(token, property.Id, body, "tenant-race-1");
        replay.StatusCode.ShouldBe(HttpStatusCode.Created);
        var original = await responses
            .First(response => response.StatusCode == HttpStatusCode.Created)
            .Content.ReadAsStringAsync();
        (await replay.Content.ReadAsStringAsync()).ShouldBe(original);
        foreach (var response in responses)
        {
            response.Dispose();
        }

        using var reused = await CreateAsync(
            token,
            property.Id,
            new { fullName = "Other" },
            "tenant-race-1"
        );
        await ProblemAsync(reused, HttpStatusCode.Conflict, "concurrency_conflict");

        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await db.Tenants.CountAsync()).ShouldBe(1);
        (await db.TenantPropertyLinks.CountAsync()).ShouldBe(1);
        (
            await db.AuditEvents.CountAsync(audit =>
                audit.Action == AuditAction.CreateTenant && audit.Outcome == AuditOutcome.Succeeded
            )
        ).ShouldBe(1);
    }

    [Test]
    public async Task AuditFailureShouldRollBackTheTenantAndItsLink()
    {
        // AC-MG02-010: a failed audit leaves nothing behind.
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("TEN-ROLLBACK");
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var services = scope.ServiceProvider;
            var context = services.GetRequiredService<IApplicationDbContext>();
            var classifier = services.GetRequiredService<IDatabaseExceptionClassifier>();
            var rejecting = new RejectingAuditService();
            var handler = new CreateTenantCommandHandler(
                context,
                services.GetRequiredService<IUser>(),
                services.GetRequiredService<IAccessService>(),
                rejecting,
                classifier,
                services.GetRequiredService<TimeProvider>(),
                new MutationExecutor(context, classifier, rejecting)
            );
            await Should.ThrowAsync<InvalidOperationException>(() =>
                handler.Handle(
                    new CreateTenantCommand(property.Id, "Rollback"),
                    CancellationToken.None
                )
            );
        }
        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await db.Tenants.CountAsync()).ShouldBe(0);
        (await db.TenantPropertyLinks.CountAsync()).ShouldBe(0);
        (await db.AuditEvents.CountAsync()).ShouldBe(0);
        owner.ShouldNotBe(Guid.Empty);
    }

    [Test]
    public async Task ExpiredOrRevokedReplayShouldNeverCreateAgain()
    {
        // AC-MG02-014
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("TEN-EXP");
        var other = await HierarchyTestSupport.AddPropertyAsync("TEN-EXP-OTHER");
        var userId = await TestApp.RunAsUserAsync("ten-exp@local", "Testing1234!", [Roles.Manager]);
        await HierarchyTestSupport.AssignAsync(owner, userId, property, Roles.Manager);
        var token = await HierarchyTestSupport.TokenAsync(userId);
        var body = new { fullName = "Không giấy tờ" };
        using (var first = await CreateAsync(token, property.Id, body, "tenant-exp-1"))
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

        using var expired = await CreateAsync(token, property.Id, body, "tenant-exp-1");
        await ProblemAsync(expired, HttpStatusCode.Conflict, "lifecycle_conflict");
        using var changed = await CreateAsync(
            token,
            property.Id,
            new { fullName = "Khác" },
            "tenant-exp-1"
        );
        await ProblemAsync(changed, HttpStatusCode.Conflict, "concurrency_conflict");

        await HierarchyTestSupport.AssignAsync(owner, userId, other, Roles.Manager);
        // Changing access invalidates old tokens, so sign in again.
        token = await HierarchyTestSupport.TokenAsync(userId);
        using var revoked = await CreateAsync(token, property.Id, body, "tenant-exp-1");
        await ProblemAsync(revoked, HttpStatusCode.NotFound, "resource_not_found");

        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await db.Tenants.CountAsync()).ShouldBe(1);
        (
            await db.AuditEvents.CountAsync(audit =>
                audit.Action == AuditAction.CreateTenant && audit.Outcome == AuditOutcome.Succeeded
            )
        ).ShouldBe(1);
    }

    [Test]
    public async Task CreateAndDocumentSearchShouldBeLimitedPerUser()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("TEN-LIMIT");
        var token = await StaffAsync(owner, "ten-limit@local", property, Roles.Manager);
        var otherToken = await StaffAsync(owner, "ten-limit-other@local", property, Roles.Manager);

        for (var index = 0; index < 20; index++)
        {
            using var allowed = await CreateAsync(
                token,
                property.Id,
                new { fullName = $"N{index}" }
            );
            allowed.StatusCode.ShouldBe(HttpStatusCode.Created);
        }
        using var limited = await CreateAsync(token, property.Id, new { fullName = "Over" });
        await ProblemAsync(limited, (HttpStatusCode)429, "http_error");
        int.Parse(limited.Headers.GetValues("Retry-After").Single()).ShouldBeInRange(1, 60);
        using var otherUser = await CreateAsync(
            otherToken,
            property.Id,
            new { fullName = "Other user" }
        );
        otherUser.StatusCode.ShouldBe(HttpStatusCode.Created);

        for (var index = 0; index < 10; index++)
        {
            using var allowed = await SearchAsync(
                token,
                property.Id,
                new { documentNumber = $"D{index}" }
            );
            allowed.StatusCode.ShouldBe(HttpStatusCode.OK);
        }
        using var limitedSearch = await SearchAsync(
            token,
            property.Id,
            new { documentNumber = "D10" }
        );
        await ProblemAsync(limitedSearch, (HttpStatusCode)429, "http_error");
        limitedSearch.Headers.Contains("Retry-After").ShouldBeTrue();
        // Name and phone searches are not limited here.
        using var byName = await SearchAsync(token, property.Id, new { fullName = "N1" });
        byName.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await TestApp.CountAsync<BHMS_Backend.Domain.Tenants.Tenant>()).ShouldBe(21);
    }

    [Test]
    public async Task SearchCriteriaShouldNeverReachLogs()
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("TEN-LOGS");
        var logs = new CapturingLoggerProvider();
        await using var factory = new LoggingWebApiFactory(
            FunctionalTestSetup.ConnectionString,
            logs
        );
        using var client = factory.CreateClient(
            new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") }
        );
        var token = await HierarchyTestSupport.TokenAsync(owner);
        var name = "Zqxjvk Privatename";
        var phone = "0987 654 321";
        var document = "PRIV0123456789";
        foreach (
            var body in new object[]
            {
                new
                {
                    fullName = name,
                    phone,
                    documentNumber = document,
                },
            }
        )
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                Route(property.Id) + "/search"
            )
            {
                Content = JsonContent.Create(body),
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await client.SendAsync(request);
            response.StatusCode.ShouldBe(
                HttpStatusCode.OK,
                await response.Content.ReadAsStringAsync()
            );
        }

        logs.Messages.ShouldNotBeEmpty();
        foreach (
            var value in new[] { "Zqxjvk", "PRIVATENAME", "0987", "987654321", "PRIV0123456789" }
        )
        {
            logs.Messages.ShouldNotContain(
                message => message.Contains(value, StringComparison.OrdinalIgnoreCase),
                value
            );
        }
    }

    private sealed class LoggingWebApiFactory(string connectionString, ILoggerProvider provider)
        : WebApiFactory(connectionString)
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureLogging(logging =>
                logging.SetMinimumLevel(LogLevel.Trace).AddProvider(provider)
            );
        }
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        private readonly ConcurrentQueue<string> _messages = new();

        public IReadOnlyCollection<string> Messages => _messages.ToArray();

        public ILogger CreateLogger(string categoryName) => new Logger(_messages);

        public void Dispose() { }

        private sealed class Logger(ConcurrentQueue<string> messages) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull
            {
                messages.Enqueue(state.ToString() ?? string.Empty);
                return null;
            }

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter
            )
            {
                var values = state is IEnumerable<KeyValuePair<string, object?>> pairs
                    ? string.Join(' ', pairs.Select(pair => $"{pair.Key}={pair.Value}"))
                    : string.Empty;
                messages.Enqueue($"{formatter(state, exception)} {values} {exception}");
            }
        }
    }

    private sealed class RejectingAuditService : IAuditService
    {
        public void StageSucceeded(AuditEventDraft auditEvent) =>
            throw new InvalidOperationException("Injected audit failure.");

        public Task WriteDeniedAsync(
            AuditEventDraft auditEvent,
            CancellationToken cancellationToken = default
        ) => throw new InvalidOperationException("Injected audit failure.");
    }
}
