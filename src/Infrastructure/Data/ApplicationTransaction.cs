using BHMS_Backend.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore.Storage;

namespace BHMS_Backend.Infrastructure.Data;

internal sealed class ApplicationTransaction(IDbContextTransaction transaction)
    : IApplicationTransaction
{
    public Task CommitAsync(CancellationToken cancellationToken = default)
    {
        return transaction.CommitAsync(cancellationToken);
    }

    public Task RollbackAsync(CancellationToken cancellationToken = default)
    {
        return transaction.RollbackAsync(cancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        return transaction.DisposeAsync();
    }
}
