using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Users.Auditing;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace BHMS_Backend.Application.FunctionalTests.Audit;

public class AuditFoundationTests : TestBase
{
    private const string ValidPassword = "AuditFoundationTesting1234!";

    [Test]
    public async Task SuccessfulAccessChangeShouldCommitOneAuditWithPreMutationActorSnapshot()
    {
        await SeedAccessModelAsync();
        var ownerId = await CreateUserAsync("audit-owner@local", Roles.Owner);
        var staffId = await CreateUserAsync("audit-staff@local");
        Guid cashierId;

        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IAccessReader>();
            cashierId = await CashierRoleIdAsync(scope);
            var propertyId = await AddPropertyAsync();
            (
                await service.SetUserAccessAsync(
                    ownerId,
                    staffId,
                    await service.GetAccessVersionAsync(staffId),
                    false,
                    [new(propertyId, cashierId, [])]
                )
            ).ShouldSucceed();
        }

        using var verificationScope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = verificationScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var auditEvent = await context.AuditEvents.SingleAsync();

        auditEvent.ResourceId.ShouldBe(staffId);
        auditEvent.Action.ShouldBe(AuditAction.ReplaceUserAccess);
        auditEvent.Outcome.ShouldBe(AuditOutcome.Succeeded);
        auditEvent.ActorId.ShouldBe(ownerId);
        auditEvent.ActorRolesJson.ShouldContain(Roles.Owner);
        auditEvent.ActorCapabilitiesJson.ShouldContain(Capabilities.AccessUsersManage);
        auditEvent.ChangesJson.ShouldContain(cashierId.ToString("D"));
        auditEvent.ReasonCode.ShouldBeNull();
    }

    [Test]
    public async Task AuditFailureShouldRollbackAccessChange()
    {
        await SeedAccessModelAsync();
        var ownerId = await CreateUserAsync("rollback-owner@local", Roles.Owner);
        var staffId = await CreateUserAsync("rollback-staff@local");

        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var service = new ComposedAccess(scope.ServiceProvider, new RejectingAuditService());
            var cashierId = await CashierRoleIdAsync(scope);
            var propertyId = await AddPropertyAsync();
            var version = await service.GetAccessVersionAsync(staffId);
            await Should.ThrowAsync<InvalidOperationException>(() =>
                service.SetUserAccessAsync(
                    ownerId,
                    staffId,
                    version,
                    false,
                    [new(propertyId, cashierId, [])]
                )
            );
        }

        using var verificationScope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var verificationContext =
            verificationScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (
            await verificationContext.UserPropertyScopes.AnyAsync(value => value.UserId == staffId)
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
        var targetId = await CreateUserAsync("audit-target@local");
        var propertyId = await AddPropertyAsync();
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IAccessReader>();
        var cashierId = await CashierRoleIdAsync(scope);
        (
            await service.SetUserAccessAsync(
                staffId,
                targetId,
                await service.GetAccessVersionAsync(targetId),
                false,
                [new(propertyId, cashierId, [])]
            )
        ).Error.Kind.ShouldBe(ApplicationErrorKind.Forbidden);
        var audit = await scope
            .ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .AuditEvents.SingleAsync();
        audit.Outcome.ShouldBe(AuditOutcome.Denied);
        audit.ChangesJson.ShouldBe("[]");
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
        return UserAuditEvents.Bootstrap(resourceId, Roles.Owner);
    }

    private static async Task<Guid> AddPropertyAsync()
    {
        var property = Property.Create("AUDIT-P", "Audit Property", null, null);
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

    private static async Task<Guid> CreateUserAsync(string email, string? role = null)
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
        if (role is not null)
        {
            (await userManager.AddToRoleAsync(user, role)).Succeeded.ShouldBeTrue();
        }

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

    private static Task<Guid> CashierRoleIdAsync(IServiceScope scope) =>
        scope
            .ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .Roles.Where(role => role.Name == Roles.CashierAccountant)
            .Select(role => role.Id)
            .SingleAsync();
}
