using System.Reflection;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Infrastructure.Identity;
using BHMS_Backend.Infrastructure.Auditing;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace BHMS_Backend.Infrastructure.Data;

public class ApplicationDbContext : IdentityDbContext<
    ApplicationUser,
    ApplicationRole,
    string,
    IdentityUserClaim<string>,
    ApplicationUserRole,
    IdentityUserLogin<string>,
    IdentityRoleClaim<string>,
    IdentityUserToken<string>>, IApplicationDbContext
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options) { }

    public DbSet<PermissionDefinition> PermissionDefinitions => Set<PermissionDefinition>();

    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();

    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ValidateAuditAppendOnly();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override async Task<int> SaveChangesAsync(
        CancellationToken cancellationToken = default)
    {
        ValidateAuditAppendOnly();
        await ValidateAccessInvariantsAsync(cancellationToken);
        return await base.SaveChangesAsync(cancellationToken);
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
            .Distinct(StringComparer.Ordinal)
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
