using System.Data;
using System.Reflection;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Domain.Billing;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Invoices;
using BHMS_Backend.Domain.Occupancies;
using BHMS_Backend.Domain.Payments;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Domain.Tenants;
using BHMS_Backend.Infrastructure.Auditing;
using BHMS_Backend.Infrastructure.Data.Interceptors;
using BHMS_Backend.Infrastructure.Idempotency;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace BHMS_Backend.Infrastructure.Data;

public class ApplicationDbContext
    : IdentityDbContext<
        ApplicationUser,
        ApplicationRole,
        Guid,
        IdentityUserClaim<Guid>,
        ApplicationUserRole,
        IdentityUserLogin<Guid>,
        IdentityRoleClaim<Guid>,
        IdentityUserToken<Guid>
    >,
        IApplicationDbContext,
        IDataProtectionKeyContext
{
    private readonly AuditScope? _auditScope;

    public ApplicationDbContext(
        DbContextOptions<ApplicationDbContext> options,
        AuditScope? auditScope = null
    )
        : base(options)
    {
        _auditScope = auditScope;
        if (auditScope is not null)
        {
            ChangeTracker.Tracked += OnTracked;
        }
    }

    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    public DbSet<Property> Properties => Set<Property>();

    public DbSet<Building> Buildings => Set<Building>();
    public DbSet<Floor> Floors => Set<Floor>();

    public DbSet<Room> Rooms => Set<Room>();

    public DbSet<Tenant> Tenants => Set<Tenant>();

    public DbSet<TenantPropertyLink> TenantPropertyLinks => Set<TenantPropertyLink>();

    public DbSet<TenantAttachment> TenantAttachments => Set<TenantAttachment>();

    public DbSet<Contract> Contracts => Set<Contract>();

    public DbSet<ContractMember> ContractMembers => Set<ContractMember>();

    public DbSet<ContractDeposit> ContractDeposits => Set<ContractDeposit>();

    public DbSet<ContractAttachment> ContractAttachments => Set<ContractAttachment>();

    public DbSet<Occupancy> Occupancies => Set<Occupancy>();

    public DbSet<Meter> Meters => Set<Meter>();

    public DbSet<MeterReading> MeterReadings => Set<MeterReading>();

    public DbSet<BillingPeriod> BillingPeriods => Set<BillingPeriod>();

    public DbSet<ServiceDefinition> Services => Set<ServiceDefinition>();

    public DbSet<ServicePolicySeries> PolicySeries => Set<ServicePolicySeries>();

    public DbSet<ServicePolicyVersion> PolicyVersions => Set<ServicePolicyVersion>();

    public DbSet<ContractServiceAssignment> ContractServiceAssignments =>
        Set<ContractServiceAssignment>();

    public DbSet<ServiceUsage> ServiceUsages => Set<ServiceUsage>();

    public DbSet<FinalizedCharge> FinalizedCharges => Set<FinalizedCharge>();

    public DbSet<ContractChargeFinalization> ContractChargeFinalizations =>
        Set<ContractChargeFinalization>();

    public DbSet<Invoice> Invoices => Set<Invoice>();

    public DbSet<InvoiceLine> InvoiceLines => Set<InvoiceLine>();

    public DbSet<InvoiceAdjustment> InvoiceAdjustments => Set<InvoiceAdjustment>();

    public DbSet<Payment> Payments => Set<Payment>();

    public DbSet<PaymentRefund> PaymentRefunds => Set<PaymentRefund>();

    public DbSet<PaymentAllocation> PaymentAllocations => Set<PaymentAllocation>();

    internal DbSet<PropertySequenceCounter> PropertySequenceCounters =>
        Set<PropertySequenceCounter>();

    public void SetOriginalVersion<TEntity>(TEntity entity, uint version)
        where TEntity : class, IVersioned =>
        Entry(entity).Property(nameof(IVersioned.Version)).OriginalValue = version;

    public void ClearTracking()
    {
        ChangeTracker.Clear();
        _auditScope?.Forget();
    }

    // Hands each tracked entity to the audit scope, which snapshots the mapped ones.
    private void OnTracked(object? sender, EntityTrackedEventArgs args)
    {
        var entry = args.Entry;
        if (entry.Metadata.FindOwnership() is not { } ownership)
        {
            _auditScope!.Track(entry.Entity, entry.State == EntityState.Added);
            return;
        }
        // An owned value is tracked after its owner in the same query; snapshot the owner again.
        if (
            args.FromQuery
            && ownership.Properties is [var key]
            && entry.Property(key.Name).CurrentValue is Guid ownerId
        )
        {
            _auditScope!.Recapture(ownership.PrincipalEntityType.ClrType, ownerId);
        }
    }

    public DbSet<UserPropertyScope> UserPropertyScopes => Set<UserPropertyScope>();

    public async Task<IApplicationTransaction> BeginSerializableTransactionAsync(
        CancellationToken cancellationToken = default
    )
    {
        return new ApplicationTransaction(
            await Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken)
        );
    }

    public async Task<IApplicationTransaction> BeginReadSnapshotAsync(
        CancellationToken cancellationToken = default
    )
    {
        var transaction = await Database.BeginTransactionAsync(
            IsolationLevel.RepeatableRead,
            cancellationToken
        );
        await Database.ExecuteSqlRawAsync("SET TRANSACTION READ ONLY", cancellationToken);
        return new ApplicationTransaction(transaction);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ValidateAuditAppendOnly();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
        SaveChangesAsync(true, cancellationToken);

    public override async Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default
    )
    {
        ValidateAuditAppendOnly();
        return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void ValidateAuditAppendOnly()
    {
        if (
            ChangeTracker
                .Entries<AuditEvent>()
                .Any(entry => entry.State is EntityState.Modified or EntityState.Deleted)
        )
        {
            throw new InvalidOperationException(AuditEvent.AppendOnlyMessage);
        }
    }

    // Added here, not through DI, so every context checks the access invariants, including ones
    // built by hand in tests and at design time.
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) =>
        optionsBuilder.AddInterceptors(AccessInvariantsInterceptor.Instance);

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        // Trigram indexes make the report search's contains-matches indexable.
        builder.HasPostgresExtension("pg_trgm");
        builder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());
    }
}
