using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Properties.Commands.SetPropertyStatus;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.CreateBuilding;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.SetBuildingStatus;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.CreateFloor;
using BHMS_Backend.Domain.Billing;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Invoices;
using BHMS_Backend.Domain.Occupancies;
using BHMS_Backend.Domain.Payments;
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
                    using var context = TestDbContext.Use(inner => new PausingContext(inner, gate));
                    return await TestApp.SendAsync(
                        new SetBuildingStatusCommand(
                            property.Id,
                            building.Id,
                            false,
                            "Close",
                            building.Version
                        )
                    );
                }),
                CaptureAsync(async () =>
                {
                    using var context = TestDbContext.Use(inner => new PausingContext(inner, gate));
                    return await TestApp.SendAsync(
                        new CreateFloorCommand(property.Id, building.Id, "F", "Floor", null)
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
                    using var context = TestDbContext.Use(inner => new PausingContext(inner, gate));
                    return await TestApp.SendAsync(
                        new SetPropertyStatusCommand(property.Id, false, "Close", property.Version)
                    );
                }),
                CaptureAsync(async () =>
                {
                    using var context = TestDbContext.Use(inner => new PausingContext(inner, gate));
                    return await TestApp.SendAsync(
                        new CreateBuildingCommand(property.Id, "RACE", "Block")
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
        public void SetOriginalVersion<TEntity>(TEntity entity, uint version)
            where TEntity : class, IVersioned => inner.SetOriginalVersion(entity, version);

        public void ClearTracking() => inner.ClearTracking();

        public DbSet<Property> Properties => inner.Properties;
        public DbSet<Building> Buildings => inner.Buildings;
        public DbSet<Floor> Floors => inner.Floors;
        public DbSet<Room> Rooms => inner.Rooms;

        public DbSet<Tenant> Tenants => inner.Tenants;

        public DbSet<TenantPropertyLink> TenantPropertyLinks => inner.TenantPropertyLinks;

        public DbSet<TenantAttachment> TenantAttachments => inner.TenantAttachments;

        public DbSet<Contract> Contracts => inner.Contracts;

        public DbSet<ContractMember> ContractMembers => inner.ContractMembers;

        public DbSet<ContractDeposit> ContractDeposits => inner.ContractDeposits;

        public DbSet<ContractAttachment> ContractAttachments => inner.ContractAttachments;

        public DbSet<Occupancy> Occupancies => inner.Occupancies;

        public DbSet<Meter> Meters => inner.Meters;

        public DbSet<MeterReading> MeterReadings => inner.MeterReadings;

        public DbSet<BillingPeriod> BillingPeriods => inner.BillingPeriods;

        public DbSet<ServiceDefinition> Services => inner.Services;

        public DbSet<ServicePolicySeries> PolicySeries => inner.PolicySeries;

        public DbSet<ServicePolicyVersion> PolicyVersions => inner.PolicyVersions;

        public DbSet<ContractServiceAssignment> ContractServiceAssignments =>
            inner.ContractServiceAssignments;

        public DbSet<ServiceUsage> ServiceUsages => inner.ServiceUsages;

        public DbSet<FinalizedCharge> FinalizedCharges => inner.FinalizedCharges;

        public DbSet<ContractChargeFinalization> ContractChargeFinalizations =>
            inner.ContractChargeFinalizations;

        public DbSet<Invoice> Invoices => inner.Invoices;

        public DbSet<InvoiceLine> InvoiceLines => inner.InvoiceLines;

        public DbSet<Payment> Payments => inner.Payments;

        public DbSet<PaymentAllocation> PaymentAllocations => inner.PaymentAllocations;

        public DbSet<PaymentRefund> PaymentRefunds => inner.PaymentRefunds;

        public DbSet<InvoiceAdjustment> InvoiceAdjustments => inner.InvoiceAdjustments;

        public Task<IApplicationTransaction> BeginSerializableTransactionAsync(
            CancellationToken cancellationToken = default
        ) => inner.BeginSerializableTransactionAsync(cancellationToken);

        public Task<IApplicationTransaction> BeginReadSnapshotAsync(
            CancellationToken cancellationToken = default
        ) => inner.BeginReadSnapshotAsync(cancellationToken);

        public async Task<int> SaveChangesAsync(CancellationToken cancellationToken)
        {
            // Both real transactions finish their authoritative reads before either writes.
            await gate.WaitAsync(cancellationToken);
            return await inner.SaveChangesAsync(cancellationToken);
        }
    }
}
