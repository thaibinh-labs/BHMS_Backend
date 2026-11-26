using System.Text.Json;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.FunctionalTests.Users;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static BHMS_Backend.Application.FunctionalTests.Access.CapabilityAuthorizationTests;

namespace BHMS_Backend.Application.FunctionalTests.Access;

public sealed class AccessAuditProducerTests : TestBase
{
    [Test]
    public async Task DeactivatingARoleShouldAuditEachMembershipItRemoves()
    {
        var owner = await UserAsync("cascade-owner", Roles.Owner);
        var staff = await UserAsync("cascade-staff");
        var p = await PropertyAsync("CASCADE-P");
        var q = await PropertyAsync("CASCADE-Q");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IAccessService>();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var manager = await RoleAsync(scope, Roles.Manager);
        var role = (
            await service.CreatePropertyRoleAsync(owner, p, "Cascade", [Capabilities.PropertyRead])
        ).ShouldSucceed();
        // The Q membership keeps the member readable, so the role can be deactivated.
        (
            await service.SetUserAccessAsync(
                owner,
                staff,
                await service.GetAccessVersionAsync(staff),
                false,
                [new(p, role.Id, []), new(q, manager.Id, [])]
            )
        ).ShouldSucceed();
        var version = (await service.GetRolesAsync(owner, p))
            .ShouldSucceed()
            .Single(item => item.Id == role.Id)
            .Version;

        (
            await service.UpdateRoleAsync(
                owner,
                role.Id,
                version,
                [Capabilities.PropertyRead],
                false
            )
        ).ShouldSucceed();

        var removal = await context
            .AuditEvents.AsNoTracking()
            .SingleAsync(value =>
                value.Action == AuditAction.ReplacePropertyAccess
                && value.ResourceId == staff
                && value.PropertyId == p
                && value.Outcome == AuditOutcome.Succeeded
            );
        var changes = JsonSerializer.Deserialize<AuditFieldChange[]>(
            removal.ChangesJson,
            new JsonSerializerOptions(JsonSerializerDefaults.Web)
        )!;
        var roleChange = changes.Single(change => change.Name == "RoleId");
        roleChange.Before.ShouldBe(role.Id.ToString("D"));
        roleChange.After.ShouldNotBe(roleChange.Before);
    }

    [Test]
    public async Task AccessProducersShouldPersistExactApprovedBeforeAndAfterValues()
    {
        var owner = await UserAsync("mapping-owner", Roles.Owner);
        var staff = await UserAsync("mapping-staff");
        var inactive = await UserAsync("mapping-inactive");
        var property = await PropertyAsync("MAPPING-P");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        var service = services.GetRequiredService<IAccessService>();
        var context = services.GetRequiredService<ApplicationDbContext>();
        (
            await new UserAccountTestClient(services).SetStatusAsync(owner, inactive, false)
        ).Value.IsActive.ShouldBeFalse();

        var role = (
            await service.CreatePropertyRoleAsync(
                owner,
                property,
                "Mapped reader",
                [Capabilities.PropertyRead]
            )
        ).ShouldSucceed();
        await AssertStored(
            AuditAction.CreateRole,
            role.Id,
            property,
            [new("Capabilities", null, "property.read")]
        );

        (
            await service.SetUserAccessAsync(
                owner,
                staff,
                await service.GetAccessVersionAsync(staff),
                false,
                [new(property, role.Id, [])]
            )
        ).ShouldSucceed();
        await AssertStored(
            AuditAction.ReplaceUserAccess,
            staff,
            null,
            [
                new("IsGlobalOwner", "False", "False"),
                new("Assignments", "", $"{property:D}:{role.Id:D}:"),
            ]
        );

        (
            await service.SetMemberAccessAsync(
                owner,
                property,
                staff,
                await service.GetAccessVersionAsync(staff),
                role.Id,
                [Capabilities.AuditRead]
            )
        ).ShouldSucceed();
        await AssertStored(
            AuditAction.ReplacePropertyAccess,
            staff,
            property,
            [
                new("RoleId", role.Id.ToString("D"), role.Id.ToString("D")),
                new("Grants", "", "audit.read"),
            ]
        );

        (
            await service.UpdateRoleAsync(
                owner,
                role.Id,
                role.Version,
                [Capabilities.PropertyRead, Capabilities.AuditRead],
                true
            )
        ).ShouldSucceed();
        await AssertStored(
            AuditAction.SetRoleCapabilities,
            role.Id,
            property,
            [
                new("Capabilities", "property.read", "audit.read,property.read"),
                new("IsActive", "True", "True"),
            ]
        );

        (await service.ResetDevelopmentAccessAsync(owner)).ShouldSucceed();
        await AssertStored(
            AuditAction.ResetDevelopmentAccess,
            owner,
            null,
            [
                new(
                    "DeactivatedStaffIds",
                    null,
                    string.Join(
                        ',',
                        new[] { staff, inactive }.Order().Select(id => id.ToString("D"))
                    )
                ),
            ]
        );

        async Task AssertStored(
            string action,
            Guid resource,
            Guid? propertyId,
            AuditFieldChange[] expected
        )
        {
            var stored = await context
                .AuditEvents.AsNoTracking()
                .SingleAsync(value =>
                    value.Action == action
                    && value.ResourceId == resource
                    && value.Outcome == AuditOutcome.Succeeded
                );
            stored.ActorId.ShouldBe(owner);
            stored.PropertyId.ShouldBe(propertyId);
            stored.ReasonCode.ShouldBeNull();
            stored.ResourceType.ShouldBe(
                action is AuditAction.CreateRole or AuditAction.SetRoleCapabilities
                    ? AuditResourceType.Role
                    : AuditResourceType.User
            );
            stored.RequiredCapability.ShouldBe(
                action is AuditAction.CreateRole or AuditAction.SetRoleCapabilities
                    ? Capabilities.AccessRolesManage
                    : Capabilities.AccessUsersManage
            );
            var changes = JsonSerializer.Deserialize<AuditFieldChange[]>(
                stored.ChangesJson,
                new JsonSerializerOptions(JsonSerializerDefaults.Web)
            );
            changes.ShouldBe(
                expected.OrderBy(value => value.Name, StringComparer.Ordinal).ToArray()
            );
        }
    }
}
