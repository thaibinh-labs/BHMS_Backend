using System.Data.Common;
using Npgsql;
using Respawn;
using Respawn.Graph;

namespace BHMS_Backend.Application.FunctionalTests.Infrastructure;

internal sealed class DatabaseResetter : IAsyncDisposable
{
    private readonly DbConnection _connection;
    private readonly Respawner _respawner;

    private DatabaseResetter(DbConnection connection, Respawner respawner)
    {
        _connection = connection;
        _respawner = respawner;
    }

    public static async Task<DatabaseResetter> CreateAsync(string connectionString)
    {
        var connection = new NpgsqlConnection(connectionString);

        await connection.OpenAsync();
        var respawner = await Respawner.CreateAsync(
            connection,
            new RespawnerOptions
            {
                DbAdapter = DbAdapter.Postgres,
                SchemasToInclude = ["public"],
                TablesToIgnore =
                [
                    new Table("public", "__EFMigrationsHistory"),
                    // Running hosts cache these keys, so they must outlive each test.
                    new Table("public", "DataProtectionKeys"),
                ],
            }
        );
        await connection.CloseAsync();
        return new DatabaseResetter(connection, respawner);
    }

    public async Task ResetAsync()
    {
        await _connection.OpenAsync();
        // Audit history is append-only even against TRUNCATE; test cleanup skips triggers for its
        // own session only (superuser, test container).
        await using (var replica = _connection.CreateCommand())
        {
            replica.CommandText = "SET session_replication_role = replica";
            await replica.ExecuteNonQueryAsync();
        }
        await _respawner.ResetAsync(_connection);
        await using (var origin = _connection.CreateCommand())
        {
            origin.CommandText = "SET session_replication_role = origin";
            await origin.ExecuteNonQueryAsync();
        }
        await _connection.CloseAsync();
    }

    public async ValueTask DisposeAsync() => await _connection.DisposeAsync();
}
