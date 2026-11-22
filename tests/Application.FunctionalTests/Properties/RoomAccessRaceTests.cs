using System.Diagnostics;
using AutoMapper;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Rooms.Commands.UpdateRoom;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Occupancies;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Domain.Tenants;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace BHMS_Backend.Application.FunctionalTests.Properties;

public sealed class RoomAccessRaceTests : TestBase
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task RevocationOrCapabilityReductionShouldWaitForAuthorizedMutationThenRejectFreshWrites(
        bool reduceCapability
    )
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var a = await HierarchyTestSupport.AddPropertyAsync("ROOM-REVOKE-A");
        var b = await HierarchyTestSupport.AddPropertyAsync("ROOM-REVOKE-B");
        var room = await RoomMutationTests.AddRoomAsync(a.Id);
        var staff = await TestApp.RunAsUserAsync("room-race-staff@local", "Testing1234!", []);
        using var setup = FunctionalTestSetup.ScopeFactory.CreateScope();
        var services = setup.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var manager = await db.Roles.SingleAsync(r => r.Name == Roles.Manager);
        var cashier = await db.Roles.SingleAsync(r => r.Name == Roles.CashierAccountant);
        var access = services.GetRequiredService<IAccessService>();
        (
            await access.SetUserAccessAsync(
                owner,
                staff,
                await access.GetAccessVersionAsync(staff),
                false,
                [
                    new PropertyAccessAssignment(a.Id, manager.Id, []),
                    new PropertyAccessAssignment(b.Id, manager.Id, []),
                ]
            )
        ).ShouldSucceed();
        var expectedVersion = await access.GetAccessVersionAsync(staff);
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var mutationScope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var mutationServices = mutationScope.ServiceProvider;
        ((TestCurrentUser)mutationServices.GetRequiredService<IUser>()).OverrideId = staff;
        var context = new HoldBeforeSaveContext(
            mutationServices.GetRequiredService<IApplicationDbContext>(),
            ready,
            release
        );
        var handler = Handler(mutationServices, context);
        var mutation = handler.Handle(
            new UpdateRoomCommand(
                room.PropertyId,
                room.Id,
                "Committed before revocation",
                null,
                200,
                3,
                null,
                null,
                room.Version
            ),
            CancellationToken.None
        );
        await ready.Task.WaitAsync(TimeSpan.FromSeconds(15));
        using var revokeScope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var revoke = revokeScope.ServiceProvider.GetRequiredService<IAccessService>();
        var revocation = revoke.SetMemberAccessAsync(
            owner,
            a.Id,
            staff,
            expectedVersion,
            reduceCapability ? cashier.Id : null,
            []
        );
        try
        {
            var timer = Stopwatch.StartNew();
            var waiting = false;
            await using var connection = new NpgsqlConnection(FunctionalTestSetup.ConnectionString);
            await connection.OpenAsync();
            while (!waiting && timer.Elapsed < TimeSpan.FromSeconds(10))
            {
                await using var command = new NpgsqlCommand(
                    "SELECT EXISTS (SELECT 1 FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock' AND query LIKE '%FOR UPDATE%')",
                    connection
                );
                waiting = (bool)(await command.ExecuteScalarAsync())!;
                if (!waiting)
                {
                    await Task.Delay(25);
                }
            }
            waiting.ShouldBeTrue(
                "the access writer must wait for the mutation's authoritative user lock"
            );
            revocation.IsCompleted.ShouldBeFalse();
        }
        finally
        {
            release.TrySetResult();
        }
        (await mutation.WaitAsync(TimeSpan.FromSeconds(20))).ShouldSucceed();
        (await revocation.WaitAsync(TimeSpan.FromSeconds(20))).ShouldSucceed();
        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var v = verify.ServiceProvider;
        ((TestCurrentUser)v.GetRequiredService<IUser>()).OverrideId = staff;
        var check = v.GetRequiredService<ApplicationDbContext>();
        var persisted = await check.Rooms.SingleAsync();
        var result = await Handler(v, check)
            .Handle(
                new UpdateRoomCommand(
                    room.PropertyId,
                    room.Id,
                    "Must not commit",
                    null,
                    300,
                    4,
                    null,
                    null,
                    persisted.Version
                ),
                CancellationToken.None
            );
        result.Error.Kind.ShouldBe(
            reduceCapability ? ApplicationErrorKind.Forbidden : ApplicationErrorKind.NotFound
        );
        await check.Entry(persisted).ReloadAsync();
        persisted.TypeLabel.ShouldBe("Committed before revocation");
        (
            await check.AuditEvents.CountAsync(audit =>
                audit.ResourceId == room.Id && audit.Outcome == "Succeeded"
            )
        ).ShouldBe(1);
    }

    private static UpdateRoomCommandHandler Handler(
        IServiceProvider s,
        IApplicationDbContext context
    ) =>
        new(
            context,
            s.GetRequiredService<IUser>(),
            s.GetRequiredService<IAccessService>(),
            s.GetRequiredService<IAuditService>(),
            s.GetRequiredService<IMapper>(),
            new MutationExecutor(
                context,
                s.GetRequiredService<IDatabaseExceptionClassifier>(),
                s.GetRequiredService<IAuditService>()
            )
        );

    private sealed class HoldBeforeSaveContext(
        IApplicationDbContext inner,
        TaskCompletionSource ready,
        TaskCompletionSource release
    ) : IApplicationDbContext
    {
        public DbSet<Property> Properties => inner.Properties;
        public DbSet<Building> Buildings => inner.Buildings;
        public DbSet<Floor> Floors => inner.Floors;
        public DbSet<Room> Rooms => inner.Rooms;

        public DbSet<Tenant> Tenants => inner.Tenants;

        public DbSet<TenantPropertyLink> TenantPropertyLinks => inner.TenantPropertyLinks;

        public DbSet<TenantAttachment> TenantAttachments => inner.TenantAttachments;

        public void ClearTracking() => inner.ClearTracking();

        public void SetOriginalPropertyVersion(Property property, uint version) =>
            inner.SetOriginalPropertyVersion(property, version);

        public void SetOriginalBuildingVersion(Building building, uint version) =>
            inner.SetOriginalBuildingVersion(building, version);

        public void SetOriginalFloorVersion(Floor floor, uint version) =>
            inner.SetOriginalFloorVersion(floor, version);

        public void SetOriginalRoomVersion(Room room, uint version) =>
            inner.SetOriginalRoomVersion(room, version);

        public DbSet<Contract> Contracts => inner.Contracts;

        public DbSet<ContractMember> ContractMembers => inner.ContractMembers;

        public DbSet<ContractDeposit> ContractDeposits => inner.ContractDeposits;

        public DbSet<ContractAttachment> ContractAttachments => inner.ContractAttachments;

        public DbSet<Occupancy> Occupancies => inner.Occupancies;

        public void SetOriginalTenantVersion(Tenant tenant, uint version) =>
            inner.SetOriginalTenantVersion(tenant, version);

        public void SetOriginalContractVersion(Contract contract, uint version) =>
            inner.SetOriginalContractVersion(contract, version);

        public Task<int> NextContractSequenceAsync(
            Guid propertyId,
            CancellationToken cancellationToken
        ) => inner.NextContractSequenceAsync(propertyId, cancellationToken);

        public Task<IApplicationTransaction> BeginSerializableTransactionAsync(
            CancellationToken cancellationToken = default
        ) => inner.BeginSerializableTransactionAsync(cancellationToken);

        public async Task<int> SaveChangesAsync(CancellationToken cancellationToken)
        {
            ready.TrySetResult();
            await release.Task.WaitAsync(TimeSpan.FromSeconds(20), cancellationToken);
            return await inner.SaveChangesAsync(cancellationToken);
        }
    }
}
