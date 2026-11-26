using System.Data;
using System.Reflection;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Occupancies;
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
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options) { }

    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    public DbSet<UserPropertyGrant> UserPropertyGrants => Set<UserPropertyGrant>();

    public DbSet<PermissionDefinition> PermissionDefinitions => Set<PermissionDefinition>();

    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();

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

    internal DbSet<PropertySequenceCounter> PropertySequenceCounters =>
        Set<PropertySequenceCounter>();

    public void SetOriginalVersion<TEntity>(TEntity entity, uint version)
        where TEntity : class, IVersioned =>
        Entry(entity).Property(nameof(IVersioned.Version)).OriginalValue = version;

    public void ClearTracking() => ChangeTracker.Clear();

    public DbSet<UserPropertyScope> UserPropertyScopes => Set<UserPropertyScope>();

    public async Task<IApplicationTransaction> BeginSerializableTransactionAsync(
        CancellationToken cancellationToken = default
    )
    {
        return new ApplicationTransaction(
            await Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken)
        );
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
        builder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());
    }
}
