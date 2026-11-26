using System.Text.Json;
using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Commands.CreateProperty;
using BHMS_Backend.Application.Properties.Commands.UpdateProperty;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.UpdateFloor;
using BHMS_Backend.Application.Users;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static BHMS_Backend.Application.FunctionalTests.Access.CapabilityAuthorizationTests;

namespace BHMS_Backend.Application.FunctionalTests.Audit;

public sealed class AuditContractTests : TestBase
{
    [TestCase("Name")]
    [TestCase("Address")]
    [TestCase("Description")]
    [TestCase("Combined")]
    [TestCase("Unchanged")]
    [TestCase("MinimizedReplacement")]
    public async Task ActualPropertyProducerShouldPersistOnlyChangedApprovedFields(string branch)
    {
        var owner = await UserAsync("contract-owner", Roles.Owner);
        var property = await PropertyAsync("CONTRACT-P");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        ((TestCurrentUser)scope.ServiceProvider.GetRequiredService<IUser>()).OverrideId = owner;
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        if (branch == "MinimizedReplacement")
        {
            var seed = await context.Properties.SingleAsync(value => value.Id == property);
            seed.UpdateDetails(
                seed.Name,
                "Original private address",
                "Original private description"
            );
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();
        }

        var before = await context
            .Properties.AsNoTracking()
            .SingleAsync(value => value.Id == property);
        await scope
            .ServiceProvider.GetRequiredService<ISender>()
            .Send(
                new UpdatePropertyCommand(
                    property,
                    branch is "Name" or "Combined" ? "Changed operational name" : before.Name,
                    branch is "Address" or "Combined" or "MinimizedReplacement"
                        ? "Private address must be minimized"
                        : before.Address,
                    branch is "Description" or "Combined" or "MinimizedReplacement"
                        ? "Private description must be minimized"
                        : before.Description,
                    before.Version
                )
            );
        var stored = await context
            .AuditEvents.AsNoTracking()
            .SingleAsync(value =>
                value.ResourceId == property && value.Action == AuditAction.UpdateProperty
            );
        using var json = JsonDocument.Parse(stored.ChangesJson);
        var names = json
            .RootElement.EnumerateArray()
            .Select(value => value.GetProperty("name").GetString())
            .Order()
            .ToArray();
        var expected = branch switch
        {
            "Combined" => new[] { "Address", "Description", "Name" },
            "MinimizedReplacement" => new[] { "Address", "Description" },
            "Unchanged" => [],
            _ => new[] { branch },
        };
        names.ShouldBe(expected);
        stored.ChangesJson.ShouldNotContain("Private address");
        stored.ChangesJson.ShouldNotContain("Private description");
        stored.ChangesJson.ShouldNotContain("Original private");

        foreach (
            var change in json
                .RootElement.EnumerateArray()
                .Where(value => value.GetProperty("name").GetString() != "Name")
        )
        {
            change
                .GetProperty("before")
                .GetString()
                .ShouldBe(branch == "MinimizedReplacement" ? "set" : "unset");
            change.GetProperty("after").GetString().ShouldBe("set");
        }

        stored.RequiredCapability.ShouldBe(Capabilities.PropertyManage);
        stored.PropertyId.ShouldBe(property);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task ActualFloorProducerShouldPreserveBeforeValuesAndNullableClearing(
        bool unchanged
    )
    {
        var owner = await UserAsync("floor-audit-owner", Roles.Owner);
        var property = await PropertyAsync("FLOOR-AUDIT-P");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        ((TestCurrentUser)services.GetRequiredService<IUser>()).OverrideId = owner;
        var context = services.GetRequiredService<ApplicationDbContext>();
        var building = Building.Create(property, "AUDIT-B", "Building");
        var floor = Floor.Create(property, building.Id, "AUDIT-F", "Before", 12);
        context.Buildings.Add(building);
        context.Floors.Add(floor);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        await services
            .GetRequiredService<ISender>()
            .Send(
                new UpdateFloorCommand(
                    property,
                    building.Id,
                    floor.Id,
                    unchanged ? "Before" : "After",
                    unchanged ? 12 : null,
                    floor.Version
                )
            );

        var stored = await context
            .AuditEvents.AsNoTracking()
            .SingleAsync(value =>
                value.ResourceId == floor.Id && value.Action == AuditAction.UpdateFloor
            );
        var changes = JsonSerializer.Deserialize<AuditFieldChange[]>(
            stored.ChangesJson,
            new JsonSerializerOptions(JsonSerializerDefaults.Web)
        );
        AuditFieldChange[] expected = unchanged
            ? []
            : [new("DisplayOrder", "12", null), new("Name", "Before", "After")];
        changes.ShouldBe(expected);
        stored.ActorId.ShouldBe(owner);
        stored.PropertyId.ShouldBe(property);
        stored.RequiredCapability.ShouldBe(Capabilities.PropertyManage);
    }

    [TestCase("Property")]
    [TestCase("Account")]
    [TestCase("Access")]
    public async Task InvalidRequiredAuditShouldRollbackBusinessChangesWithoutDenial(string module)
    {
        var owner = await UserAsync("guard-owner", Roles.Owner);
        var staff = await UserAsync("guard-staff");
        var property = await PropertyAsync("GUARD-P");
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var services = scope.ServiceProvider;
            ((TestCurrentUser)services.GetRequiredService<IUser>()).OverrideId = owner;
            var rejecting = new CorruptingAuditService(
                services.GetRequiredService<ApplicationAuditService>()
            );
            ((TestAuditService)services.GetRequiredService<IAuditService>()).Override = rejecting;
            var sender = services.GetRequiredService<ISender>();
            var access = services.GetRequiredService<IAccessReader>();
            Func<Task> change = module switch
            {
                "Property" => async () =>
                {
                    await sender.Send(
                        new CreatePropertyCommand("MUST-ROLLBACK", "Guarded", null, null)
                    );
                },
                "Account" => async () =>
                {
                    await sender.Send(
                        new SetUserAccountStatusCommand(
                            staff,
                            await access.GetAccessVersionAsync(staff),
                            false,
                            "Deactivate"
                        )
                    );
                },
                _ => async () =>
                {
                    var cashier = await services
                        .GetRequiredService<ApplicationDbContext>()
                        .Roles.SingleAsync(value => value.Name == Roles.CashierAccountant);
                    await sender.Send(
                        new ReplaceUserAccessCommand(
                            staff,
                            await access.GetAccessVersionAsync(staff),
                            false,
                            [new(property, cashier.Id, [])]
                        )
                    );
                },
            };
            await Should.ThrowAsync<AuditContractViolationException>(change);
            rejecting.Denials.ShouldBe(0);
        }
        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await db.Properties.AsNoTracking().ToListAsync()).ShouldNotContain(value =>
            value.Code.Value == "MUST-ROLLBACK"
        );
        (await db.UserPropertyScopes.AnyAsync(value => value.UserId == staff)).ShouldBeFalse();
        (await db.Users.SingleAsync(value => value.Id == staff)).IsActive.ShouldBeTrue();
        (await db.AuditEvents.CountAsync()).ShouldBe(0);
    }

    private sealed class CorruptingAuditService(IAuditService inner) : IAuditService
    {
        public int Denials { get; private set; }

        public void StageSucceeded(AuditEventDraft auditEvent) =>
            inner.StageSucceeded(
                auditEvent with
                {
                    Changes = [new("Unclassified", null, "must never be stored")],
                }
            );

        public Task WriteDeniedAsync(
            AuditEventDraft auditEvent,
            CancellationToken cancellationToken = default
        )
        {
            Denials++;

            return inner.WriteDeniedAsync(auditEvent, cancellationToken);
        }
    }
}
