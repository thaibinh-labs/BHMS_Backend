using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Infrastructure.Auditing;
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
            var result = await service.CreateRoleAsync(
                ownerId,
                "AuditedRole",
                [Capabilities.PropertyRead]);

            result.Result.Succeeded.ShouldBeTrue();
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
                scope.ServiceProvider.GetRequiredService<IPropertyScopeResolver>());

            await Should.ThrowAsync<InvalidOperationException>(() => service.CreateRoleAsync(
                ownerId,
                "MustRollback",
                [Capabilities.PropertyRead]));
        }

        using var verificationScope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var verificationContext = verificationScope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();
        (await verificationContext.Roles.AnyAsync(role => role.Name == "MustRollback"))
            .ShouldBeFalse();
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
        var verificationContext = verificationScope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();
        (await verificationContext.AuditEvents.AnyAsync(auditEvent =>
            auditEvent.ResourceId == resourceId)).ShouldBeFalse();
    }

    [Test]
    public async Task DeniedSensitiveMutationShouldUseStableReasonWithoutSubmittedPayload()
    {
        const string submittedRoleName = "secret-role-name-that-must-not-be-audited";
        const string submittedCapability = "secret.capability.that.must.not.be.audited";
        await SeedAccessModelAsync();
        var ownerId = await CreateUserAsync("denied-owner@local", Roles.Owner);

        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IAccessService>();
            var result = await service.CreateRoleAsync(
                ownerId,
                submittedRoleName,
                [submittedCapability]);

            result.Result.Succeeded.ShouldBeFalse();
            result.Result.ErrorCode.ShouldBe(AuditReasonCode.UnknownCapability);
        }

        using var verificationScope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = verificationScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var auditEvent = await context.AuditEvents.SingleAsync();
        var persistedText = string.Join('|',
            auditEvent.ActorRolesJson,
            auditEvent.ActorCapabilitiesJson,
            auditEvent.Action,
            auditEvent.ResourceType,
            auditEvent.ResourceId?.ToString("D"),
            auditEvent.ReasonCode,
            auditEvent.ChangesJson);

        auditEvent.Outcome.ShouldBe(AuditOutcome.Denied);
        auditEvent.ReasonCode.ShouldBe(AuditReasonCode.UnknownCapability);
        auditEvent.ChangesJson.ShouldBe("[]");
        persistedText.ShouldNotContain(submittedRoleName);
        persistedText.ShouldNotContain(submittedCapability);
        (await context.Roles.AnyAsync(role => role.Name == submittedRoleName)).ShouldBeFalse();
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
            await Should.ThrowAsync<PostgresException>(() => context.Database.ExecuteSqlRawAsync(
                "DELETE FROM \"AuditEvents\""));
        }
    }

    private static AuditEventDraft CreateDraft(Guid resourceId)
    {
        return new AuditEventDraft(
            AuditActorSnapshot.System,
            AuditAction.BootstrapOwner,
            null,
            AuditResourceType.User,
            resourceId,
            null,
            null,
            Array.Empty<AuditFieldChange>());
    }

    private static async Task SeedAccessModelAsync()
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        await scope.ServiceProvider
            .GetRequiredService<ApplicationDbContextInitialiser>()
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
            CancellationToken cancellationToken = default)
        {
            throw new InvalidOperationException("Injected audit failure.");
        }
    }
}
