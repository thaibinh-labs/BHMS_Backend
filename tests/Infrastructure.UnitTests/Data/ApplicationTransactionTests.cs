using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Infrastructure.UnitTests.Data;

public sealed class ApplicationTransactionTests
{
    [Test]
    public async Task AWrappedSerializationFailureAtCommitShouldNotBeRolledBackAgain()
    {
        var inner = new TestTransaction(
            new InvalidOperationException(
                "Commit failed.",
                new PostgresException(
                    "conflict",
                    "ERROR",
                    "ERROR",
                    PostgresErrorCodes.SerializationFailure
                )
            )
        );
        var transaction = new ApplicationTransaction(inner);

        await Should.ThrowAsync<InvalidOperationException>(() => transaction.CommitAsync());
        await transaction.RollbackAsync();

        // PostgreSQL already rolled back the failed Serializable COMMIT.
        inner.RollbackCalls.ShouldBe(0);
    }

    private sealed class TestTransaction(Exception commitFailure) : IDbContextTransaction
    {
        public int RollbackCalls { get; private set; }

        public Guid TransactionId { get; } = Guid.NewGuid();

        public void Commit() => throw commitFailure;

        public Task CommitAsync(CancellationToken cancellationToken = default) =>
            Task.FromException(commitFailure);

        public void Rollback() => RollbackCalls++;

        public Task RollbackAsync(CancellationToken cancellationToken = default)
        {
            RollbackCalls++;
            return Task.CompletedTask;
        }

        public void Dispose() { }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
