using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BHMS_Backend.Infrastructure.Data.Interceptors;

/// <summary>
/// The last guard for the role table: role ownership and the protected Owner role, checked before
/// every save, synchronous or not.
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
    }
}
