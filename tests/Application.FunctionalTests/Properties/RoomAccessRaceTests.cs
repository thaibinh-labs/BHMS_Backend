using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Rooms.Commands.UpdateRoom;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Application.FunctionalTests.Properties;

public sealed class RoomAccessRaceTests : TestBase
{
    // Access is read once per request, so a revocation takes effect on the next request.
    [TestCase(false)]
    [TestCase(true)]
    public async Task RevocationOrCapabilityReductionShouldRejectTheNextWrite(bool reduceCapability)
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var a = await HierarchyTestSupport.AddPropertyAsync("ROOM-REVOKE-A");
        var b = await HierarchyTestSupport.AddPropertyAsync("ROOM-REVOKE-B");
        var room = await RoomMutationTests.AddRoomAsync(a.Id);
        var staff = await TestApp.RunAsUserAsync("room-race-staff@local", "Testing1234!", []);
        using var setup = FunctionalTestSetup.ScopeFactory.CreateScope();
        var access = setup.ServiceProvider.GetRequiredService<IAccessReader>();
        (
            await access.SetUserAccessAsync(
                owner,
                staff,
                await access.GetAccessVersionAsync(staff),
                false,
                [new PropertyAccessAssignment(a.Id, Roles.Manager), new(b.Id, Roles.Manager)]
            )
        ).ShouldSucceed();
        (
            await TestApp.SendAsync(Update(room.Version, "Committed before revocation"))
        ).ShouldSucceed();

        PropertyAccessAssignment[] remaining = reduceCapability
            ? [new(a.Id, Roles.CashierAccountant), new(b.Id, Roles.Manager)]
            : [new(b.Id, Roles.Manager)];
        (
            await access.SetUserAccessAsync(
                owner,
                staff,
                await access.GetAccessVersionAsync(staff),
                false,
                remaining
            )
        ).ShouldSucceed();

        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var check = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await check.Rooms.AsNoTracking().SingleAsync();
        var result = await TestApp.SendAsync(Update(persisted.Version, "Must not commit"));
        result.Error.Kind.ShouldBe(
            reduceCapability ? ApplicationErrorKind.Forbidden : ApplicationErrorKind.NotFound
        );
        (await check.Rooms.AsNoTracking().SingleAsync()).TypeLabel.ShouldBe(
            "Committed before revocation"
        );
        (
            await check.AuditEvents.CountAsync(audit =>
                audit.ResourceId == room.Id && audit.Outcome == "Succeeded"
            )
        ).ShouldBe(1);

        UpdateRoomCommand Update(uint version, string label) =>
            new(room.PropertyId, room.Id, label, null, 200, 3, null, null, version);
    }
}
