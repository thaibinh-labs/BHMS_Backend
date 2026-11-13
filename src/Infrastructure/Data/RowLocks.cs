using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

namespace BHMS_Backend.Infrastructure.Data;

internal static class RowLocks
{
    /// <summary>
    /// Locks the rows of <typeparamref name="TEntity"/> with the given ids until the transaction
    /// ends: FOR UPDATE for a write, FOR SHARE for a read. One statement locks all of them.
    /// </summary>
    internal static async Task LockAsync<TEntity>(
        this DbContext context,
        IEnumerable<Guid> ids,
        bool write,
        CancellationToken cancellationToken
    )
        where TEntity : class
    {
        if (context.Database.CurrentTransaction is null)
        {
            // A write lock outside a transaction would protect nothing; read locks are optional.
            if (write)
            {
                throw new InvalidOperationException("A write lock needs an open transaction.");
            }

            return;
        }

        var keys = ids.Distinct().ToArray();
        if (keys.Length == 0)
        {
            return;
        }

        // Table and key names come from the EF model, never from input; the ids stay a parameter.
        var entity = context.Model.FindEntityType(typeof(TEntity))!;
        var sql = context.GetService<ISqlGenerationHelper>();
        var table = sql.DelimitIdentifier(entity.GetTableName()!, entity.GetSchema());
        var key = sql.DelimitIdentifier(
            entity.FindPrimaryKey()!.Properties.Single().GetColumnName()
        );
        var mode = write ? "UPDATE" : "SHARE";

        // PostgreSQL locks rows in the order it returns them, so every writer locks in key order
        // and two writers can't deadlock.
        var statement = $"SELECT 1 FROM {table} WHERE {key} = ANY({{0}}) ORDER BY {key} FOR {mode}";
        await context.Database.ExecuteSqlRawAsync(statement, [keys], cancellationToken);
    }
}
