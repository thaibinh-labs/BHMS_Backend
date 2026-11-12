using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace BHMS_Backend.Application.FunctionalTests.Infrastructure;

public class AuditFoundationTests : TestBase
{
    private const string ValidPassword = "AuditFoundationTesting1234!";

    [Test]
    public async Task SuccessfulRoleMutationShouldCommitOneAuditWithPreMutationActorSnapshot()
    {
        await SeedAccessModelAsync();
        var ownerId = await CreateUserAsync("audit-owner@local", Roles.Owner);

        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IAccessService>();
            var propertyId = await AddPropertyAsync();
            var result = (
                await service.CreatePropertyRoleAsync(
                    ownerId,
                    propertyId,
                    "AuditedRole",
                    [Capabilities.PropertyRead]
                )
            ).ShouldSucceed();

            result.Id.ShouldNotBe(Guid.Empty);
        }

        using var verificationScope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = verificationScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var auditEvent = await context.AuditEvents.SingleAsync();
        var roleExists = await context.Roles.AnyAsync(role => role.Id == auditEvent.ResourceId);

        roleExists.ShouldBeTrue();
        auditEvent.Action.ShouldBe(AuditAction.CreateRole);
        auditEvent.Outcome.ShouldBe(AuditOutcome.Succeeded);
        auditEvent.ActorId.ShouldBe(ownerId);
        auditEvent.ActorRolesJson.ShouldContain(Roles.Owner);
        auditEvent.ActorCapabilitiesJson.ShouldContain(Capabilities.AccessRolesManage);
        auditEvent.ChangesJson.ShouldContain(Capabilities.PropertyRead);
        auditEvent.ReasonCode.ShouldBeNull();
    }

    [Test]
    public async Task AuditFailureShouldRollbackRoleCreatedByIdentityStore()
    {
        await SeedAccessModelAsync();
        var ownerId = await CreateUserAsync("rollback-owner@local", Roles.Owner);

        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var service = new AccessService(
                context,
                scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>(),
                scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(),
                new RejectingAuditService(),
                scope.ServiceProvider.GetRequiredService<TimeProvider>(),
                scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Hosting.IHostEnvironment>(),
                scope.ServiceProvider.GetRequiredService<IDatabaseExceptionClassifier>(),
                new MutationExecutor(
                    context,
                    scope.ServiceProvider.GetRequiredService<IDatabaseExceptionClassifier>(),
                    new RejectingAuditService()
                )
            );

            var propertyId = await AddPropertyAsync();
            await Should.ThrowAsync<InvalidOperationException>(() =>
                service.CreatePropertyRoleAsync(
                    ownerId,
                    propertyId,
                    "MustRollback",
                    [Capabilities.PropertyRead]
                )
            );
        }

        using var verificationScope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var verificationContext =
            verificationScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (
            await verificationContext.Roles.AnyAsync(role => role.DisplayName == "MustRollback")
        ).ShouldBeFalse();
        (await verificationContext.AuditEvents.AnyAsync()).ShouldBeFalse();
    }

    [Test]
    public async Task ExplicitRollbackShouldNotLeaveSucceededAudit()
    {
        var resourceId = Guid.CreateVersion7();

        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var auditService = scope.ServiceProvider.GetRequiredService<IAuditService>();
            await using var transaction = await context.Database.BeginTransactionAsync();

            auditService.StageSucceeded(CreateDraft(resourceId));
            await context.SaveChangesAsync();
            await transaction.RollbackAsync();
        }

        using var verificationScope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var verificationContext =
            verificationScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (
            await verificationContext.AuditEvents.AnyAsync(auditEvent =>
                auditEvent.ResourceId == resourceId
            )
        ).ShouldBeFalse();
    }

    [Test]
    public async Task DeniedSensitiveMutationShouldUseStableReasonWithoutSubmittedPayload()
    {
        await SeedAccessModelAsync();
        var staffId = await CreateUserAsync("audit-denied@local", Roles.Manager);
        var propertyId = await AddPropertyAsync();
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IAccessService>();
        (
            await service.CreatePropertyRoleAsync(
                staffId,
                propertyId,
                "sensitive-role-name",
                [Capabilities.PropertyRead]
            )
        ).Error.Kind.ShouldBe(
            BHMS_Backend.Application.Common.Results.ApplicationErrorKind.NotFound
        );
        var audit = await scope
            .ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .AuditEvents.SingleAsync();
        audit.Outcome.ShouldBe(AuditOutcome.Denied);
        audit.ChangesJson.ShouldNotContain("sensitive-role-name");
    }

    [Test]
    public async Task AuditEventShouldRejectEfAndDirectDatabaseMutation()
    {
        using (var setupScope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var context = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var auditService = setupScope.ServiceProvider.GetRequiredService<IAuditService>();
            auditService.StageSucceeded(CreateDraft(Guid.CreateVersion7()));
            await context.SaveChangesAsync();
        }

        using (var efScope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var context = efScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var auditEvent = await context.AuditEvents.SingleAsync();
            context.Remove(auditEvent);
            await Should.ThrowAsync<InvalidOperationException>(() => context.SaveChangesAsync());
        }

        using (var sqlScope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var context = sqlScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            // DELETE, UPDATE and TRUNCATE all bypass EF; the database itself refuses each one.
            foreach (
                var statement in new[]
                {
                    "DELETE FROM \"AuditEvents\"",
                    "UPDATE \"AuditEvents\" SET \"Outcome\" = 'Denied'",
                    "TRUNCATE \"AuditEvents\"",
                }
            )
            {
                (
                    await Should.ThrowAsync<PostgresException>(() =>
                        context.Database.ExecuteSqlRawAsync(statement)
                    )
                ).MessageText.ShouldContain("append-only");
            }
            (await context.AuditEvents.CountAsync()).ShouldBe(1);
        }
    }

    private static AuditEventDraft CreateDraft(Guid resourceId)
    {
        return BHMS_Backend.Application.Users.Auditing.UserAuditEvents.Bootstrap(
            resourceId,
            Roles.Owner
        );
    }

    private static async Task<Guid> AddPropertyAsync()
    {
        var property = BHMS_Backend.Domain.Properties.Property.Create(
            "AUDIT-P",
            "Audit Property",
            null,
            null
        );
        await TestApp.AddAsync(property);

        return property.Id;
    }

    private static async Task SeedAccessModelAsync()
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        await scope
            .ServiceProvider.GetRequiredService<ApplicationDbContextInitialiser>()
            .TrySeedAsync();
    }

    private static async Task<Guid> CreateUserAsync(string email, string role)
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            IsActive = true,
        };

        (await userManager.CreateAsync(user, ValidPassword)).Succeeded.ShouldBeTrue();
        (await userManager.AddToRoleAsync(user, role)).Succeeded.ShouldBeTrue();

        return user.Id;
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
