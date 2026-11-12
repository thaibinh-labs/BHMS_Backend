using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace BHMS_Backend.Infrastructure.Data;

internal static class RowLocks
{
    internal static Task LockUsersAsync(
        this DatabaseFacade database,
        IEnumerable<Guid> ids,
        bool write,
        CancellationToken cancellationToken
    ) => LockAsync(database, ids, write, users: true, cancellationToken);

    internal static Task LockRolesAsync(
        this DatabaseFacade database,
        IEnumerable<Guid> ids,
        bool write,
        CancellationToken cancellationToken
    ) => LockAsync(database, ids, write, users: false, cancellationToken);

    private static async Task LockAsync(
        DatabaseFacade database,
        IEnumerable<Guid> ids,
        bool write,
        bool users,
        CancellationToken cancellationToken
    )
    {
        if (database.CurrentTransaction is null)
        {
            // A write lock outside a transaction would protect nothing; read locks are optional.
            if (write)
            {
                throw new InvalidOperationException("A write lock needs an open transaction.");
            }

            return;
        }

        // Sorted ids give every writer the same lock order, so two writers can't deadlock.
        foreach (var id in ids.Distinct().Order())
        {
            await (
                (users, write) switch
                {
                    (true, true) => database.ExecuteSqlInterpolatedAsync(
                        $"SELECT 1 FROM \"AspNetUsers\" WHERE \"Id\" = {id} FOR UPDATE",
                        cancellationToken
                    ),
                    (true, false) => database.ExecuteSqlInterpolatedAsync(
                        $"SELECT 1 FROM \"AspNetUsers\" WHERE \"Id\" = {id} FOR SHARE",
                        cancellationToken
                    ),
                    (false, true) => database.ExecuteSqlInterpolatedAsync(
                        $"SELECT 1 FROM \"AspNetRoles\" WHERE \"Id\" = {id} FOR UPDATE",
                        cancellationToken
                    ),
                    (false, false) => database.ExecuteSqlInterpolatedAsync(
                        $"SELECT 1 FROM \"AspNetRoles\" WHERE \"Id\" = {id} FOR SHARE",
                        cancellationToken
                    ),
                }
            );
        }
    }
}
