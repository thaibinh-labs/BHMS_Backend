using AutoMapper;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Commands.SetPropertyStatus;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.CreateBuilding;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.SetBuildingStatus;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.CreateFloor;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Occupancies;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Domain.Tenants;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Application.FunctionalTests.Properties;

public sealed class HierarchyConcurrencyTests : TestBase
{
    [Test]
    public async Task BuildingDeactivationAndFloorCreationShouldHaveOneValidWinner()
    {
        await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("RACE-BUILDING");
        var building = await HierarchyTestSupport.AddBuildingAsync(property, "B");
        var gate = new SaveGate();
        var results = await Task.WhenAll(
                CaptureAsync(async () =>
                {
                    using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
                    var services = scope.ServiceProvider;
                    var context = new PausingContext(
                        services.GetRequiredService<IApplicationDbContext>(),
                        gate
                    );
                    var handler = new SetBuildingStatusCommandHandler(
                        context,
                        services.GetRequiredService<IUser>(),
                        services.GetRequiredService<IAccessService>(),
                        services.GetRequiredService<IAuditService>(),
                        services.GetRequiredService<IMapper>(),
                        new MutationExecutor(
                            context,
                            services.GetRequiredService<IDatabaseExceptionClassifier>(),
                            services.GetRequiredService<IAuditService>()
                        )
                    );
                    return await handler.Handle(
                        new SetBuildingStatusCommand(
                            property.Id,
                            building.Id,
                            false,
                            "Close",
                            building.Version
                        ),
                        CancellationToken.None
                    );
                }),
                CaptureAsync(async () =>
                {
                    using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
                    var services = scope.ServiceProvider;
                    var context = new PausingContext(
                        services.GetRequiredService<IApplicationDbContext>(),
                        gate
                    );
                    var handler = new CreateFloorCommandHandler(
                        context,
                        services.GetRequiredService<IUser>(),
                        services.GetRequiredService<IAccessService>(),
                        services.GetRequiredService<IAuditService>(),
                        services.GetRequiredService<IDatabaseExceptionClassifier>(),
                        services.GetRequiredService<IMapper>(),
                        new MutationExecutor(
                            context,
                            services.GetRequiredService<IDatabaseExceptionClassifier>(),
                            services.GetRequiredService<IAuditService>()
                        )
                    );
                    return await handler.Handle(
                        new CreateFloorCommand(property.Id, building.Id, "F", "Floor", null),
                        CancellationToken.None
                    );
                })
            )
            .WaitAsync(TimeSpan.FromSeconds(30));
        results.Count(result => result is null).ShouldBe(1);
        results.Single(result => result is not null).ShouldBe(ApplicationErrorKind.Concurrency);
        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var finalBuilding = await db
            .Buildings.AsNoTracking()
            .SingleAsync(item => item.Id == building.Id);
        var hasActiveFloor = await db.Floors.AnyAsync(item =>
            item.BuildingId == building.Id && item.Status == PropertyStatus.Active
        );
        (finalBuilding.Status == PropertyStatus.Inactive && hasActiveFloor).ShouldBeFalse();
        (
            await db.AuditEvents.CountAsync(item =>
                item.PropertyId == property.Id && item.Outcome == "Succeeded"
            )
        ).ShouldBe(1);
    }

    [Test]
    public async Task PropertyDeactivationAndBuildingCreationShouldHaveOneValidWinner()
    {
        await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync("RACE-PARENT");
        var gate = new SaveGate();
        var results = await Task.WhenAll(
                CaptureAsync(async () =>
                {
                    using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
                    var services = scope.ServiceProvider;
                    var context = new PausingContext(
                        services.GetRequiredService<IApplicationDbContext>(),
                        gate
                    );
                    var handler = new SetPropertyStatusCommandHandler(
                        context,
                        services.GetRequiredService<IUser>(),
                        services.GetRequiredService<IAccessService>(),
                        services.GetRequiredService<IPropertyScopeResolver>(),
                        services.GetRequiredService<IAuditService>(),
                        services.GetRequiredService<IMapper>(),
                        new MutationExecutor(
                            context,
                            services.GetRequiredService<IDatabaseExceptionClassifier>(),
                            services.GetRequiredService<IAuditService>()
                        )
                    );
                    return await handler.Handle(
                        new SetPropertyStatusCommand(property.Id, false, "Close", property.Version),
                        CancellationToken.None
                    );
                }),
                CaptureAsync(async () =>
                {
                    using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
                    var services = scope.ServiceProvider;
                    var context = new PausingContext(
                        services.GetRequiredService<IApplicationDbContext>(),
                        gate
                    );
                    var handler = new CreateBuildingCommandHandler(
                        context,
                        services.GetRequiredService<IUser>(),
                        services.GetRequiredService<IAccessService>(),
                        services.GetRequiredService<IAuditService>(),
                        services.GetRequiredService<IDatabaseExceptionClassifier>(),
                        services.GetRequiredService<IMapper>(),
                        new MutationExecutor(
                            context,
                            services.GetRequiredService<IDatabaseExceptionClassifier>(),
                            services.GetRequiredService<IAuditService>()
                        )
                    );
                    return await handler.Handle(
                        new CreateBuildingCommand(property.Id, "RACE", "Block"),
                        CancellationToken.None
                    );
                })
            )
            .WaitAsync(TimeSpan.FromSeconds(30));

        results.Count(result => result is null).ShouldBe(1);
        results.Single(result => result is not null).ShouldBe(ApplicationErrorKind.Concurrency);
        using var verify = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var finalProperty = await db
            .Properties.AsNoTracking()
            .SingleAsync(item => item.Id == property.Id);
        var hasActiveBuilding = await db.Buildings.AnyAsync(item =>
            item.PropertyId == property.Id && item.Status == PropertyStatus.Active
        );
        (finalProperty.Status == PropertyStatus.Inactive && hasActiveBuilding).ShouldBeFalse();
        (
            await db.AuditEvents.CountAsync(item =>
                item.PropertyId == property.Id && item.Outcome == "Succeeded"
            )
        ).ShouldBe(1);
    }

    private static async Task<ApplicationErrorKind?> CaptureAsync<T>(Func<Task<Result<T>>> action)
    {
        var result = await action();
        return result.IsFailure ? result.Error.Kind : null;
    }

    internal sealed class SaveGate
    {
        private readonly TaskCompletionSource _ready = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        private int _arrivals;

        public async Task WaitAsync(CancellationToken cancellationToken)
        {
            if (Interlocked.Increment(ref _arrivals) == 2)
            {
                _ready.TrySetResult();
            }
            await _ready.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
        }
    }

    internal sealed class PausingContext(IApplicationDbContext inner, SaveGate gate)
        : IApplicationDbContext
    {
        public void ClearTracking() => inner.ClearTracking();

        public DbSet<Property> Properties => inner.Properties;
        public DbSet<Building> Buildings => inner.Buildings;
        public DbSet<Floor> Floors => inner.Floors;
        public DbSet<Room> Rooms => inner.Rooms;

        public DbSet<Tenant> Tenants => inner.Tenants;

        public DbSet<TenantPropertyLink> TenantPropertyLinks => inner.TenantPropertyLinks;

        public DbSet<TenantAttachment> TenantAttachments => inner.TenantAttachments;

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

        public void SetOriginalFloorVersion(Floor floor, uint version) =>
            inner.SetOriginalFloorVersion(floor, version);

        public void SetOriginalPropertyVersion(Property property, uint version) =>
            inner.SetOriginalPropertyVersion(property, version);

        public void SetOriginalBuildingVersion(Building building, uint version) =>
            inner.SetOriginalBuildingVersion(building, version);

        public Task<IApplicationTransaction> BeginSerializableTransactionAsync(
            CancellationToken cancellationToken = default
        ) => inner.BeginSerializableTransactionAsync(cancellationToken);

        public async Task<int> SaveChangesAsync(CancellationToken cancellationToken)
        {
            // Both real transactions finish their authoritative reads before either writes.
            await gate.WaitAsync(cancellationToken);
            return await inner.SaveChangesAsync(cancellationToken);
        }
    }
}
