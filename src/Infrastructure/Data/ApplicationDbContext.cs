using System.Data;
using System.Reflection;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Occupancies;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Domain.Tenants;
using BHMS_Backend.Infrastructure.Auditing;
using BHMS_Backend.Infrastructure.Idempotency;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
// The inherited Roles table hides the role-name constants.
using RoleNames = BHMS_Backend.Domain.Constants.Roles;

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

    internal DbSet<ContractCodeCounter> ContractCodeCounters => Set<ContractCodeCounter>();

    public void SetOriginalRoomVersion(Room room, uint version) =>
        Entry(room).Property(candidate => candidate.Version).OriginalValue = version;

    public void SetOriginalTenantVersion(Tenant tenant, uint version) =>
        Entry(tenant).Property(candidate => candidate.Version).OriginalValue = version;

    public void SetOriginalContractVersion(Contract contract, uint version) =>
        Entry(contract).Property(candidate => candidate.Version).OriginalValue = version;

    public async Task<int> NextContractSequenceAsync(
        Guid propertyId,
        CancellationToken cancellationToken
    )
    {
        // One atomic upsert: the first call inserts 1, later calls add 1, and the row lock holds
        // until commit. Interpolation turns the id into a parameter.
        var next = await Database
            .SqlQuery<int>(
                $"""
                INSERT INTO "ContractCodeCounters" ("PropertyId", "LastSequence")
                VALUES ({propertyId}, 1)
                ON CONFLICT ("PropertyId") DO UPDATE
                SET "LastSequence" = "ContractCodeCounters"."LastSequence" + 1
                RETURNING "LastSequence" AS "Value"
                """
            )
            .ToListAsync(cancellationToken);
        return next.Single();
    }

    public void ClearTracking() => ChangeTracker.Clear();

    public void SetOriginalFloorVersion(Floor floor, uint version)
    {
        Entry(floor).Property(candidate => candidate.Version).OriginalValue = version;
    }

    public void SetOriginalBuildingVersion(Building building, uint version)
    {
        Entry(building).Property(candidate => candidate.Version).OriginalValue = version;
    }

    public DbSet<UserPropertyScope> UserPropertyScopes => Set<UserPropertyScope>();

    public void SetOriginalPropertyVersion(Property property, uint version)
    {
        Entry(property).Property(candidate => candidate.Version).OriginalValue = version;
    }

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
        // EF also exposes synchronous writes. Apply the same guards at that compatibility
        // boundary so callers cannot bypass them; normal application writes use SaveChangesAsync.
        ValidateAccessInvariantsAsync(CancellationToken.None).GetAwaiter().GetResult();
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
        await ValidateAccessInvariantsAsync(cancellationToken);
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

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());
    }

    private async Task ValidateAccessInvariantsAsync(CancellationToken cancellationToken)
    {
        foreach (
            var entry in ChangeTracker
                .Entries<ApplicationRole>()
                .Where(entry => entry.State is EntityState.Added or EntityState.Modified)
        )
        {
            if (
                entry.Entity.IsDefault && entry.Entity.PropertyId is not null
                || !entry.Entity.IsDefault
                    && entry.Entity.IsActive
                    && entry.Entity.PropertyId is null
            )
            {
                throw new InvalidOperationException(
                    "Default roles are global; active custom roles require Property ownership."
                );
            }
            if (
                entry.State == EntityState.Modified
                && entry.Entity.PropertyId
                    != entry.OriginalValues.GetValue<Guid?>(nameof(ApplicationRole.PropertyId))
            )
            {
                throw new InvalidOperationException("Role ownership cannot be changed.");
            }
        }

        foreach (
            var entry in ChangeTracker
                .Entries<UserPropertyScope>()
                .Where(entry =>
                    (entry.State is EntityState.Added or EntityState.Modified)
                    && entry.Entity.IsActive
                )
        )
        {
            var membership = entry.Entity;
            var role = await Roles
                .AsNoTracking()
                .SingleOrDefaultAsync(role => role.Id == membership.RoleId, cancellationToken);
            if (role is null || !MembershipEligibility.IsAssignable(role, membership.PropertyId))
            {
                throw new InvalidOperationException(
                    "Active membership requires one assignable role in the same Property."
                );
            }
        }

        if (
            ChangeTracker
                .Entries<UserPropertyGrant>()
                .Any(entry =>
                    (entry.State is EntityState.Added or EntityState.Modified)
                    && entry.Entity.IsActive
                    && !CapabilityCatalog.IsPropertyEligible(entry.Entity.CapabilityKey)
                )
        )
        {
            throw new InvalidOperationException(
                "Individual grants must reference known property-eligible capabilities."
            );
        }

        if (
            ChangeTracker
                .Entries<PermissionDefinition>()
                .Any(entry =>
                    entry.State == EntityState.Added && !CapabilityCatalog.IsKnown(entry.Entity.Key)
                )
        )
        {
            throw new InvalidOperationException(
                "PermissionDefinition keys must come from the code-owned capability catalog."
            );
        }

        if (
            ChangeTracker
                .Entries<RolePermission>()
                .Any(entry =>
                    entry.Entity.IsActive
                    && entry.State is EntityState.Added or EntityState.Modified
                    && !CapabilityCatalog.IsKnown(entry.Entity.PermissionKey)
                )
        )
        {
            throw new InvalidOperationException(
                "RolePermission cannot activate an unknown capability key."
            );
        }

        foreach (var entry in ChangeTracker.Entries<ApplicationRole>())
        {
            var wasProtected =
                entry.State != EntityState.Added
                && entry.OriginalValues.GetValue<bool>(nameof(ApplicationRole.IsProtected));
            if (
                entry.Entity.IsProtected
                && !wasProtected
                && (
                    !entry.Entity.IsDefault
                    || !entry.Entity.IsActive
                    || entry.Entity.Name != RoleNames.Owner
                )
            )
            {
                throw new InvalidOperationException(
                    "Only the active default Owner role can be marked as protected."
                );
            }

            if (entry.State == EntityState.Deleted && wasProtected)
            {
                throw new InvalidOperationException("The protected Owner role cannot be deleted.");
            }

            if (entry.State == EntityState.Modified && wasProtected)
            {
                var originalName = entry.OriginalValues.GetValue<string>(
                    nameof(ApplicationRole.Name)
                );
                var originalNormalizedName = entry.OriginalValues.GetValue<string>(
                    nameof(ApplicationRole.NormalizedName)
                );
                if (
                    !entry.Entity.IsProtected
                    || !entry.Entity.IsDefault
                    || !entry.Entity.IsActive
                    || entry.Entity.Name != originalName
                    || entry.Entity.NormalizedName != originalNormalizedName
                )
                {
                    throw new InvalidOperationException(
                        "The protected Owner role cannot be renamed, disabled, or unprotected."
                    );
                }
            }
        }

        var affectedCriticalMappings = ChangeTracker
            .Entries<RolePermission>()
            .Where(entry =>
                CapabilityCatalog.CriticalOwnerKeys.Contains(entry.Entity.PermissionKey)
                && (
                    entry.State == EntityState.Deleted
                    || (entry.State == EntityState.Modified && !entry.Entity.IsActive)
                )
            )
            .Select(entry => entry.Entity.RoleId)
            .Distinct()
            .ToArray();
        if (affectedCriticalMappings.Length == 0)
        {
            return;
        }

        var affectsProtectedRole = await Roles
            .AsNoTracking()
            .AnyAsync(
                role => affectedCriticalMappings.Contains(role.Id) && role.IsProtected,
                cancellationToken
            );
        if (affectsProtectedRole)
        {
            throw new InvalidOperationException(
                "Critical access-management capabilities cannot be removed from the protected Owner role."
            );
        }
    }
}
