using System.Collections.Concurrent;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using static BHMS_Backend.Application.FunctionalTests.Access.CapabilityAuthorizationTests;

namespace BHMS_Backend.Application.FunctionalTests.Access;

public sealed class AccessFailurePersistenceTests : TestBase
{
    [Test]
    public async Task RequiredDenialFailureShouldPropagateEvenWhenItLooksRetryable()
    {
        var owner = await UserAsync("denial-owner", Roles.Owner);
        var staff = await UserAsync("denial-staff");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var failure = new PostgresException(
            "Injected independent audit failure.",
            "",
            "",
            PostgresErrorCodes.SerializationFailure
        );
        var audit = new DeniedFailureAudit(TestAuditEventWriter.Of(services).Inner, failure);
        var access = new ComposedAccess(services, audit);
        (
            // A stale version is a business rejection, so its denial must be written.
            await Should.ThrowAsync<PostgresException>(() =>
                access.SetUserAccessAsync(owner, staff, Guid.NewGuid(), false, [])
            )
        ).ShouldBeSameAs(failure);
        audit.Attempts.ShouldBe(1);
        db.Database.CurrentTransaction.ShouldBeNull();
        db.ChangeTracker.Entries().ShouldBeEmpty();
        (await db.AuditEvents.AnyAsync()).ShouldBeFalse();
    }

    private sealed class DeniedFailureAudit(IAuditEventWriter inner, Exception failure)
        : IAuditEventWriter
    {
        public int Attempts { get; private set; }

        public void StageSucceeded(ValidatedAuditEvent draft) => inner.StageSucceeded(draft);

        public Task WriteDeniedAsync(
            ValidatedAuditEvent draft,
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
