using BHMS_Backend.Domain.Billing;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Invoices;
using BHMS_Backend.Domain.Occupancies;
using BHMS_Backend.Domain.Payments;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Common.Interfaces;

public interface IApplicationDbContext
{
    DbSet<Property> Properties { get; }

    DbSet<Building> Buildings { get; }

    DbSet<Floor> Floors { get; }

    DbSet<Room> Rooms { get; }

    DbSet<Tenant> Tenants { get; }

    DbSet<TenantPropertyLink> TenantPropertyLinks { get; }

    DbSet<TenantAttachment> TenantAttachments { get; }

    DbSet<Contract> Contracts { get; }

    DbSet<ContractMember> ContractMembers { get; }

    DbSet<ContractDeposit> ContractDeposits { get; }

    DbSet<ContractAttachment> ContractAttachments { get; }

    DbSet<Occupancy> Occupancies { get; }

    DbSet<Meter> Meters { get; }

    DbSet<MeterReading> MeterReadings { get; }

    DbSet<BillingPeriod> BillingPeriods { get; }

    DbSet<ServiceDefinition> Services { get; }

    DbSet<ServicePolicySeries> PolicySeries { get; }

    DbSet<ServicePolicyVersion> PolicyVersions { get; }

    DbSet<ContractServiceAssignment> ContractServiceAssignments { get; }

    DbSet<ServiceUsage> ServiceUsages { get; }

    DbSet<FinalizedCharge> FinalizedCharges { get; }

    DbSet<ContractChargeFinalization> ContractChargeFinalizations { get; }

    DbSet<Invoice> Invoices { get; }

    DbSet<InvoiceLine> InvoiceLines { get; }

    DbSet<InvoiceAdjustment> InvoiceAdjustments { get; }

    DbSet<Payment> Payments { get; }

    DbSet<PaymentRefund> PaymentRefunds { get; }

    DbSet<PaymentAllocation> PaymentAllocations { get; }

    /// <summary>Makes the next save compare against the version the client sent.</summary>
    void SetOriginalVersion<TEntity>(TEntity entity, uint version)
        where TEntity : class, IVersioned;

    Task<IApplicationTransaction> BeginSerializableTransactionAsync(
        CancellationToken cancellationToken = default
    );

    /// <summary>A read-only snapshot: every query until it ends sees the same committed data.</summary>
    Task<IApplicationTransaction> BeginReadSnapshotAsync(
        CancellationToken cancellationToken = default
    );

    Task<int> SaveChangesAsync(CancellationToken cancellationToken);

    void ClearTracking();
}
