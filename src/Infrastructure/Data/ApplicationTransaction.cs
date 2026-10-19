using BHMS_Backend.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace BHMS_Backend.Infrastructure.Data;

internal sealed class ApplicationTransaction(IDbContextTransaction transaction)
    : IApplicationTransaction
{
    private bool _completed;

    public async Task CommitAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await transaction.CommitAsync(cancellationToken);
            _completed = true;
        }
        catch (PostgresException exception)
            when (exception.SqlState == PostgresErrorCodes.SerializationFailure)
        {
            // PostgreSQL has already rolled back a failed Serializable COMMIT.
            _completed = true;
            throw;
        }
    }

    public async Task RollbackAsync(CancellationToken cancellationToken = default)
    {
        // A provider may already complete the transaction when Serializable commit fails.
        // Preserve that original failure instead of attempting rollback on a completed transaction.
        if (_completed)
        {
            return;
        }
        await transaction.RollbackAsync(cancellationToken);
        _completed = true;
    }

    public ValueTask DisposeAsync()
    {
        return transaction.DisposeAsync();
    }
}
