using System.Collections.Concurrent;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using static BHMS_Backend.Application.FunctionalTests.Infrastructure.CapabilityAuthorizationTests;

namespace BHMS_Backend.Application.FunctionalTests.Infrastructure;

public sealed class AccessFailurePersistenceTests : TestBase
{
    [TestCase("serialization", 3)]
    [TestCase("optimistic", 3)]
    [TestCase("serialization", 2)]
    [TestCase("deadlock", 3)]
    [TestCase("deadlock", 2)]
    [TestCase("unknown", 1)]
    public async Task IntermediateRoleSaveShouldRollbackAndUseSharedTransientRetryPolicy(
        string mode,
        int failures
    )
    {
        var owner = await UserAsync("fault-owner", BHMS_Backend.Domain.Constants.Roles.Owner);
        var property = await PropertyAsync("FAULT");
        var probe = new SaveProbe(mode, failures);
        await using var root = new WebApiFactory(FunctionalTestSetup.ConnectionString);
        await using var factory = root.WithWebHostBuilder(builder =>
            builder
                .UseEnvironment("Production")
                .UseSetting("Cors:AllowedOrigins:0", "https://localhost")
                .ConfigureTestServices(services =>
                    services.AddScoped<ApplicationDbContext>(provider => new FaultContext(
                        provider.GetRequiredService<DbContextOptions<ApplicationDbContext>>(),
                        probe
                    ))
                )
        );
        using var scope = factory.Services.CreateScope();
        var access = scope.ServiceProvider.GetRequiredService<IAccessService>();
        if (mode == "unknown")
        {
            await Should.ThrowAsync<PostgresException>(() =>
                access.CreatePropertyRoleAsync(
                    owner,
                    property,
                    "Injected",
                    [Capabilities.PropertyRead]
                )
            );
        }
        else
        {
            var result = await access.CreatePropertyRoleAsync(
                owner,
                property,
                "Injected",
                [Capabilities.PropertyRead]
            );
            if (failures == 2)
            {
                result.IsSuccess.ShouldBeTrue();
            }
            else
            {
                result.Error.Kind.ShouldBe(ApplicationErrorKind.Concurrency);
                result.Error.DenialReasonCode.ShouldBeNull();
                result.Error.CurrentVersion.ShouldBeNull();
            }
        }
        probe.InsertAttempts.ShouldBe(mode is "unknown" or "optimistic" ? 1 : 3);
        probe.RoleIds.Distinct().Count().ShouldBe(1);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.Database.CurrentTransaction.ShouldBeNull();
        if (failures != 2)
        {
            db.ChangeTracker.Entries().ShouldBeEmpty();
        }

        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var persisted = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await persisted.Roles.CountAsync(role => role.DisplayName == "Injected")).ShouldBe(
            failures == 2 ? 1 : 0
        );
        (
            await persisted.AuditEvents.CountAsync(audit => audit.Action == AuditAction.CreateRole)
        ).ShouldBe(failures == 2 ? 1 : 0);
    }

    [Test]
    public async Task RealRoleNameConstraintRaceShouldReturnOneDuplicateAndOneSuccessWithOneDenial()
    {
        var owner = await UserAsync("role-race-owner", BHMS_Backend.Domain.Constants.Roles.Owner);
        var property = await PropertyAsync("ROLE-RACE");
        var probe = new SaveProbe("race", 0);
        await using var root = new WebApiFactory(FunctionalTestSetup.ConnectionString);
        await using var factory = root.WithWebHostBuilder(builder =>
            builder
                .UseEnvironment("Production")
                .UseSetting("Cors:AllowedOrigins:0", "https://localhost")
                .ConfigureTestServices(services =>
                    services.AddScoped<ApplicationDbContext>(provider => new FaultContext(
                        provider.GetRequiredService<DbContextOptions<ApplicationDbContext>>(),
                        probe
                    ))
                )
        );
        async Task<BHMS_Backend.Application.Common.Results.Result<BHMS_Backend.Application.Access.RoleAccessDto>> CreateAsync()
        {
            using var scope = factory.Services.CreateScope();
            // Isolate the real named-constraint path from Identity's pre-insert duplicate lookup.
            // Production validators and database constraints remain unchanged.
            scope
                .ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>()
                .RoleValidators.Clear();
            return await scope
                .ServiceProvider.GetRequiredService<IAccessService>()
                .CreatePropertyRoleAsync(owner, property, "Race", [Capabilities.PropertyRead]);
        }
        var results = await Task.WhenAll(CreateAsync(), CreateAsync())
            .WaitAsync(TimeSpan.FromSeconds(30));
        results.Count(result => result.IsSuccess).ShouldBe(1);
        var failure = results.Single(result => result.IsFailure).Error;
        failure.Kind.ShouldBe(ApplicationErrorKind.Duplicate);
        failure.DenialReasonCode.ShouldBe(AuditReasonCode.DuplicateRole);
        probe.ProviderFailures.ShouldContain(exception =>
            exception.SqlState == PostgresErrorCodes.UniqueViolation
            && exception.ConstraintName == "RoleNameIndex"
        );
        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await db.Roles.CountAsync(role => role.DisplayName == "Race")).ShouldBe(1);
        (
            await db.AuditEvents.CountAsync(audit =>
                audit.Action == AuditAction.CreateRole && audit.Outcome == AuditOutcome.Succeeded
            )
        ).ShouldBe(1);
        (
            await db.AuditEvents.SingleAsync(audit =>
                audit.Action == AuditAction.CreateRole && audit.Outcome == AuditOutcome.Denied
            )
        ).ReasonCode.ShouldBe(AuditReasonCode.DuplicateRole);
    }

    [Test]
    public async Task RequiredDenialFailureShouldPropagateEvenWhenItLooksRetryable()
    {
        var owner = await UserAsync("denial-owner", BHMS_Backend.Domain.Constants.Roles.Owner);
        var property = await PropertyAsync("DENIAL-FAULT");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var failure = new PostgresException(
            "Injected independent audit failure.",
            "",
            "",
            PostgresErrorCodes.SerializationFailure
        );
        var audit = new DeniedFailureAudit(services.GetRequiredService<IAuditService>(), failure);
        var access = new AccessService(
            db,
            services.GetRequiredService<RoleManager<ApplicationRole>>(),
            services.GetRequiredService<UserManager<ApplicationUser>>(),
            audit,
            TimeProvider.System,
            services.GetRequiredService<IHostEnvironment>(),
            services.GetRequiredService<IDatabaseExceptionClassifier>(),
            new MutationExecutor(
                db,
                services.GetRequiredService<IDatabaseExceptionClassifier>(),
                audit
            )
        );
        (
            await Should.ThrowAsync<PostgresException>(() =>
                access.CreatePropertyRoleAsync(owner, property, "Rejected", ["unknown.capability"])
            )
        ).ShouldBeSameAs(failure);
        audit.Attempts.ShouldBe(1);
        db.Database.CurrentTransaction.ShouldBeNull();
        db.ChangeTracker.Entries().ShouldBeEmpty();
        (await db.AuditEvents.AnyAsync()).ShouldBeFalse();
        (await db.Roles.AnyAsync(role => role.DisplayName == "Rejected")).ShouldBeFalse();
    }

    private sealed class DeniedFailureAudit(IAuditService inner, Exception failure) : IAuditService
    {
        public int Attempts { get; private set; }

        public void StageSucceeded(AuditEventDraft draft) => inner.StageSucceeded(draft);

        public Task WriteDeniedAsync(
            AuditEventDraft draft,
            CancellationToken cancellationToken = default
        )
        {
            Attempts++;
            throw failure;
        }
    }

    private sealed class SaveProbe(string mode, int failures)
    {
        public string Mode { get; } = mode;
        public int Remaining = failures;
        public int InsertAttempts;
        public ConcurrentBag<Guid> RoleIds { get; } = [];
        public ConcurrentBag<PostgresException> ProviderFailures { get; } = [];
        public TaskCompletionSource Ready { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class FaultContext(
        DbContextOptions<ApplicationDbContext> options,
        SaveProbe probe
    ) : ApplicationDbContext(options)
    {
        public override async Task<int> SaveChangesAsync(
            CancellationToken cancellationToken = default
        )
        {
            var insertsRole = ChangeTracker
                .Entries<ApplicationRole>()
                .Any(entry =>
                    entry.State == EntityState.Added
                    && entry.Entity.DisplayName == (probe.Mode == "race" ? "Race" : "Injected")
                );
            if (insertsRole)
            {
                foreach (
                    var entry in ChangeTracker
                        .Entries<ApplicationRole>()
                        .Where(entry => entry.State == EntityState.Added)
                )
                {
                    probe.RoleIds.Add(entry.Entity.Id);
                }
                var arrival = Interlocked.Increment(ref probe.InsertAttempts);
                if (probe.Mode == "race")
                {
                    if (arrival >= 2)
                    {
                        probe.Ready.TrySetResult();
                    }

                    await probe.Ready.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
                }
            }
            int saved;
            try
            {
                saved = await base.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException exception)
                when (exception.InnerException is PostgresException postgres)
            {
                probe.ProviderFailures.Add(postgres);
                throw;
            }
            if (insertsRole && Interlocked.Decrement(ref probe.Remaining) >= 0)
            {
                if (probe.Mode == "optimistic")
                {
                    throw new DbUpdateConcurrencyException("Injected after real role save.");
                }

                throw new PostgresException(
                    "Injected after real role save.",
                    "",
                    "",
                    probe.Mode switch
                    {
                        "unknown" => PostgresErrorCodes.UniqueViolation,
                        "deadlock" => PostgresErrorCodes.DeadlockDetected,
                        _ => PostgresErrorCodes.SerializationFailure,
                    },
                    constraintName: probe.Mode == "unknown" ? "UnrelatedConstraint" : null
                );
            }
            return saved;
        }
    }
}
