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

namespace BHMS_Backend.Application.FunctionalTests.Users;

public sealed class UserMutationPersistenceTests : TestBase
{
    // One attempt: a conflict returns 409 and anything else propagates, after a full rollback.
    [TestCase("serialization", "identity")]
    [TestCase("deadlock", "identity")]
    [TestCase("optimistic", "identity")]
    [TestCase("unknown", "identity")]
    [TestCase("serialization", "audit")]
    [TestCase("deadlock", "audit")]
    [TestCase("optimistic", "audit")]
    public async Task AccountCreationShouldRollbackIntermediateIdentityWritesAfterOneAttempt(
        string mode,
        string phase
    )
    {
        await TestApp.RunAsOwnerAsync();
        var probe = new SaveProbe(mode, 1, phase);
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
        if (mode == "unknown")
        {
            await Should.ThrowAsync<PostgresException>(() => sender.Send(command));
        }
        else
        {
            var result = await sender.Send(command);
            result.Error.Kind.ShouldBe(ApplicationErrorKind.Concurrency);
            result.Error.CurrentVersion.ShouldBeNull();
            result.Error.DenialReasonCode.ShouldBeNull();
        }

        probe.InsertedIds.Count.ShouldBe(1);
        probe.FailureAttempts.ShouldBe(1);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.Database.CurrentTransaction.ShouldBeNull();
        db.ChangeTracker.Entries().ShouldBeEmpty();
        (await db.SaveChangesAsync()).ShouldBe(0);

        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var persisted = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var id = probe.InsertedIds.Single();
        (await persisted.Users.AnyAsync(user => user.Id == id)).ShouldBeFalse();
        (await persisted.UserRoles.AnyAsync(role => role.UserId == id)).ShouldBeFalse();
        (await persisted.UserPropertyScopes.AnyAsync(item => item.UserId == id)).ShouldBeFalse();
        (await persisted.AuditEvents.AnyAsync(item => item.ResourceId == id)).ShouldBeFalse();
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
