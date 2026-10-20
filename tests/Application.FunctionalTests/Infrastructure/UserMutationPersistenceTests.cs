using System.Collections.Concurrent;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Users;
using BHMS_Backend.Infrastructure.Auditing;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using MediatR;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace BHMS_Backend.Application.FunctionalTests.Infrastructure;

public sealed class UserMutationPersistenceTests : TestBase
{
    [TestCase("serialization", 3, "identity")]
    [TestCase("deadlock", 2, "identity")]
    [TestCase("optimistic", 3, "identity")]
    [TestCase("unknown", 1, "identity")]
    [TestCase("serialization", 3, "audit")]
    [TestCase("deadlock", 2, "audit")]
    [TestCase("optimistic", 3, "audit")]
    public async Task AccountCreationShouldRollbackIntermediateIdentityWritesAndUseSharedFailurePolicy(
        string mode,
        int failures,
        string phase
    )
    {
        await TestApp.RunAsOwnerAsync();
        var probe = new SaveProbe(mode, failures, phase);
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
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var command = new CreateUserAccountCommand(
            new("retry-account@local", "Retry account"),
            new("SyntheticCredential1234!"),
            new(true, []),
            "Onboarding"
        );
        Result<UserAccountDto>? result = null;
        if (mode == "unknown")
        {
            await Should.ThrowAsync<PostgresException>(() => sender.Send(command));
        }
        else
        {
            result = await sender.Send(command);
            if (failures == 2)
            {
                result.IsSuccess.ShouldBeTrue();
            }
            else
            {
                result.Error.Kind.ShouldBe(ApplicationErrorKind.Concurrency);
                result.Error.CurrentVersion.ShouldBeNull();
                result.Error.DenialReasonCode.ShouldBeNull();
            }
        }

        var expectedAttempts = mode is "optimistic" or "unknown" ? 1 : 3;
        probe.InsertedIds.Count.ShouldBe(expectedAttempts);
        probe.InsertedIds.Distinct().Count().ShouldBe(1);
        probe.FailureAttempts.ShouldBe(failures == 2 ? 3 : expectedAttempts);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.Database.CurrentTransaction.ShouldBeNull();
        if (failures != 2)
        {
            db.ChangeTracker.Entries().ShouldBeEmpty();
            (await db.SaveChangesAsync()).ShouldBe(0);
        }

        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var persisted = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var id = probe.InsertedIds.First();
        var expectedCount = failures == 2 ? 1 : 0;
        (await persisted.Users.CountAsync(user => user.Id == id)).ShouldBe(expectedCount);
        (await persisted.UserRoles.CountAsync(role => role.UserId == id)).ShouldBe(expectedCount);
        (await persisted.UserPropertyScopes.AnyAsync(item => item.UserId == id)).ShouldBeFalse();
        (await persisted.UserPropertyGrants.AnyAsync(item => item.UserId == id)).ShouldBeFalse();
        var audits = await persisted
            .AuditEvents.AsNoTracking()
            .Where(item => item.ResourceId == id)
            .ToListAsync();
        audits.Count.ShouldBe(expectedCount);
        if (expectedCount == 1)
        {
            audits.Single().Outcome.ShouldBe(AuditOutcome.Succeeded);
            audits.Single().WorkflowReference.ShouldBe($"user-onboarding:{id:D}");
            result!.Value.Id.ShouldBe(id);
            result.Value.AccessVersion.ShouldBe(
                (await persisted.Users.SingleAsync(user => user.Id == id)).AccessVersion
            );
        }
    }

    private sealed class SaveProbe(string mode, int failures, string phase)
    {
        public string Mode { get; } = mode;
        public string Phase { get; } = phase;
        public int Remaining = failures;
        public int FailureAttempts;
        public ConcurrentBag<Guid> InsertedIds { get; } = [];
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
            var insert = ChangeTracker
                .Entries<ApplicationUser>()
                .FirstOrDefault(entry =>
                    entry.State == EntityState.Added
                    && entry.Entity.UserName == "retry-account@local"
                );
            if (insert is not null)
            {
                probe.InsertedIds.Add(insert.Entity.Id);
            }
            var audit = ChangeTracker
                .Entries<AuditEvent>()
                .Any(entry =>
                    entry.State == EntityState.Added
                    && entry.Entity.Action == AuditAction.CreateUser
                );
            var inject = probe.Phase == "identity" ? insert is not null : audit;
            var saved = await base.SaveChangesAsync(cancellationToken);
            if (inject)
            {
                Interlocked.Increment(ref probe.FailureAttempts);
                if (Interlocked.Decrement(ref probe.Remaining) >= 0)
                {
                    if (probe.Mode == "optimistic")
                    {
                        throw new DbUpdateConcurrencyException(
                            "Injected after a real account save."
                        );
                    }
                    throw new PostgresException(
                        "Injected after a real account save.",
                        "",
                        "",
                        probe.Mode switch
                        {
                            "deadlock" => PostgresErrorCodes.DeadlockDetected,
                            "unknown" => PostgresErrorCodes.UniqueViolation,
                            _ => PostgresErrorCodes.SerializationFailure,
                        },
                        constraintName: probe.Mode == "unknown" ? "UnrelatedConstraint" : null
                    );
                }
            }
            return saved;
        }
    }
}
