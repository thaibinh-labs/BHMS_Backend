using System.Reflection;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Infrastructure.Identity;
using BHMS_Backend.Infrastructure.Auditing;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using System.Data;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Infrastructure.Data;

public class ApplicationDbContext : IdentityDbContext<
    ApplicationUser,
    ApplicationRole,
    Guid,
    IdentityUserClaim<Guid>,
    ApplicationUserRole,
    IdentityUserLogin<Guid>,
    IdentityRoleClaim<Guid>,
    IdentityUserToken<Guid>>, IApplicationDbContext
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options) { }

    public DbSet<PermissionDefinition> PermissionDefinitions => Set<PermissionDefinition>();

    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();

    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    public DbSet<Property> Properties => Set<Property>();
    public DbSet<Building> Buildings => Set<Building>();
    public DbSet<Floor> Floors => Set<Floor>();
    public DbSet<Room> Rooms => Set<Room>();

    public void SetOriginalPropertyVersion(Property property, uint version)
    {
        var entry = Entry(property);
        entry.Property(candidate => candidate.Version).OriginalValue = version;
        // Ensure even an idempotent update checks the caller's xmin token.
        entry.Property(candidate => candidate.Name).IsModified = true;
    }

    public void SetOriginalBuildingVersion(Building building, uint version)
    {
        var entry = Entry(building);
        entry.Property(candidate => candidate.Version).OriginalValue = version;
        entry.Property(candidate => candidate.Name).IsModified = true;
    }

    public void SetOriginalFloorVersion(Floor floor, uint version)
    {
        var entry = Entry(floor);
        entry.Property(candidate => candidate.Version).OriginalValue = version;
        entry.Property(candidate => candidate.Name).IsModified = true;
    }

    public void SetOriginalRoomVersion(Room room, uint version)
    {
        var entry = Entry(room);
        entry.Property(candidate => candidate.Version).OriginalValue = version;
        entry.Property(candidate => candidate.TypeLabel).IsModified = true;
    }

    public DbSet<UserPropertyScope> UserPropertyScopes => Set<UserPropertyScope>();

    public async Task<IApplicationTransaction> BeginSerializableTransactionAsync(
        CancellationToken cancellationToken = default)
    {
        return new ApplicationTransaction(await Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken));
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        StampHierarchyNormalizedCodes();
        ValidateAuditAppendOnly();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override async Task<int> SaveChangesAsync(
        CancellationToken cancellationToken = default)
    {
        StampHierarchyNormalizedCodes();
        ValidateAuditAppendOnly();
        await ValidateAccessInvariantsAsync(cancellationToken);
        return await base.SaveChangesAsync(cancellationToken);
    }

    private void StampHierarchyNormalizedCodes()
    {
        foreach (var entry in ChangeTracker.Entries<Building>().Where(x => x.State == EntityState.Added))
            entry.Property<string>("NormalizedCode").CurrentValue = entry.Entity.Code.NormalizedValue;
        foreach (var entry in ChangeTracker.Entries<Floor>().Where(x => x.State == EntityState.Added))
            entry.Property<string>("NormalizedCode").CurrentValue = entry.Entity.Code.NormalizedValue;
        foreach (var entry in ChangeTracker.Entries<Room>().Where(x => x.State == EntityState.Added))
        {
            entry.Property<string>("NormalizedCode").CurrentValue = entry.Entity.Code.NormalizedValue;
            entry.Property<string>("NormalizedTypeLabel").CurrentValue = entry.Entity.TypeLabel.ToUpperInvariant();
        }
        foreach (var entry in ChangeTracker.Entries<Room>().Where(x => x.State == EntityState.Modified
            && x.Property(candidate => candidate.TypeLabel).IsModified))
        {
            entry.Property<string>("NormalizedTypeLabel").CurrentValue = entry.Entity.TypeLabel.ToUpperInvariant();
            entry.Property<string>("NormalizedTypeLabel").IsModified = true;
        }
    }

    private void ValidateAuditAppendOnly()
    {
        if (ChangeTracker.Entries<AuditEvent>()
            .Any(entry => entry.State is EntityState.Modified or EntityState.Deleted))
        {
            throw new InvalidOperationException("AuditEvent records are append-only.");
        }
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());
    }

    private async Task ValidateAccessInvariantsAsync(
        CancellationToken cancellationToken)
    {
        if (ChangeTracker.Entries<PermissionDefinition>()
            .Any(entry => entry.State == EntityState.Added
                && !CapabilityCatalog.IsKnown(entry.Entity.Key)))
        {
            throw new InvalidOperationException(
                "PermissionDefinition keys must come from the code-owned capability catalog.");
        }

        if (ChangeTracker.Entries<RolePermission>()
            .Any(entry => entry.Entity.IsActive
                && entry.State is EntityState.Added or EntityState.Modified
                && !CapabilityCatalog.IsKnown(entry.Entity.PermissionKey)))
        {
            throw new InvalidOperationException(
                "RolePermission cannot activate an unknown capability key.");
        }

        foreach (var entry in ChangeTracker.Entries<ApplicationRole>())
        {
            var wasProtected = entry.State != EntityState.Added
                && entry.OriginalValues.GetValue<bool>(nameof(ApplicationRole.IsProtected));
            if (entry.Entity.IsProtected
                && !wasProtected
                && (!entry.Entity.IsDefault
                    || !entry.Entity.IsActive
                    || entry.Entity.Name != BHMS_Backend.Domain.Constants.Roles.Owner))
            {
                throw new InvalidOperationException(
                    "Only the active default Owner role can be marked as protected.");
            }

            if (entry.State == EntityState.Deleted && wasProtected)
            {
                throw new InvalidOperationException("The protected Owner role cannot be deleted.");
            }

            if (entry.State == EntityState.Modified && wasProtected)
            {
                var originalName = entry.OriginalValues.GetValue<string>(nameof(ApplicationRole.Name));
                var originalNormalizedName = entry.OriginalValues
                    .GetValue<string>(nameof(ApplicationRole.NormalizedName));
                if (!entry.Entity.IsProtected
                    || !entry.Entity.IsDefault
                    || !entry.Entity.IsActive
                    || entry.Entity.Name != originalName
                    || entry.Entity.NormalizedName != originalNormalizedName)
                {
                    throw new InvalidOperationException(
                        "The protected Owner role cannot be renamed, disabled, or unprotected.");
                }
            }
        }

        var affectedCriticalMappings = ChangeTracker.Entries<RolePermission>()
            .Where(entry => CapabilityCatalog.CriticalOwnerKeys.Contains(entry.Entity.PermissionKey)
                && (entry.State == EntityState.Deleted
                    || (entry.State == EntityState.Modified && !entry.Entity.IsActive)))
            .Select(entry => entry.Entity.RoleId)
            .Distinct()
            .ToArray();
        if (affectedCriticalMappings.Length == 0)
        {
            return;
        }

        var affectsProtectedRole = await Roles
            .AsNoTracking()
            .AnyAsync(role => affectedCriticalMappings.Contains(role.Id) && role.IsProtected,
                cancellationToken);
        if (affectsProtectedRole)
        {
            throw new InvalidOperationException(
                "Critical access-management capabilities cannot be removed from the protected Owner role.");
        }
    }
}
