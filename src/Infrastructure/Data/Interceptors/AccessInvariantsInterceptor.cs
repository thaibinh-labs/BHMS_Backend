using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BHMS_Backend.Infrastructure.Data.Interceptors;

/// <summary>
/// The last guard for the access tables: role ownership, membership eligibility and the protected
/// Owner role, checked before every save, synchronous or not.
/// </summary>
internal sealed class AccessInvariantsInterceptor : SaveChangesInterceptor
{
    public static AccessInvariantsInterceptor Instance { get; } = new();

    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result
    )
    {
        if (eventData.Context is ApplicationDbContext context)
        {
            ValidateAsync(context, CancellationToken.None).GetAwaiter().GetResult();
        }
        return result;
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default
    )
    {
        if (eventData.Context is ApplicationDbContext context)
        {
            await ValidateAsync(context, cancellationToken);
        }
        return result;
    }

    private static async Task ValidateAsync(
        ApplicationDbContext context,
        CancellationToken cancellationToken
    )
    {
        foreach (
            var entry in context
                .ChangeTracker.Entries<ApplicationRole>()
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
            var entry in context
                .ChangeTracker.Entries<UserPropertyScope>()
                .Where(entry =>
                    (entry.State is EntityState.Added or EntityState.Modified)
                    && entry.Entity.IsActive
                )
        )
        {
            var membership = entry.Entity;
            var role = await context
                .Roles.AsNoTracking()
                .SingleOrDefaultAsync(role => role.Id == membership.RoleId, cancellationToken);
            if (role is null || !MembershipEligibility.IsAssignable(role, membership.PropertyId))
            {
                throw new InvalidOperationException(
                    "Active membership requires one assignable role in the same Property."
                );
            }
        }

        if (
            context
                .ChangeTracker.Entries<UserPropertyGrant>()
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
            context
                .ChangeTracker.Entries<PermissionDefinition>()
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
            context
                .ChangeTracker.Entries<RolePermission>()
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

        foreach (var entry in context.ChangeTracker.Entries<ApplicationRole>())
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
                    || entry.Entity.Name != Roles.Owner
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

        var affectedCriticalMappings = context
            .ChangeTracker.Entries<RolePermission>()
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

        var affectsProtectedRole = await context
            .Roles.AsNoTracking()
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
