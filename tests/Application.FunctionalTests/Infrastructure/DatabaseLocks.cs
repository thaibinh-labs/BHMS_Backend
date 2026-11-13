using System.Diagnostics;
using Npgsql;

namespace BHMS_Backend.Application.FunctionalTests.Infrastructure;

internal static class DatabaseLocks
{
    /// <summary>
    /// Proof that a concurrent writer is blocked: some session in the test database is waiting on
    /// a row or table lock. Polls instead of sleeping, so a slow machine can't fake a pass, and
    /// doesn't match SQL text, so a query change can't break it. Tests run one at a time.
    /// </summary>
    public static async Task<bool> SomeoneIsWaitingAsync(TimeSpan? timeout = null)
    {
        var limit = timeout ?? TimeSpan.FromSeconds(10);
        var timer = Stopwatch.StartNew();
        await using var connection = new NpgsqlConnection(FunctionalTestSetup.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT EXISTS (
                SELECT 1 FROM pg_stat_activity
                WHERE datname = current_database() AND wait_event_type = 'Lock'
            )
            """,
            connection
        );
        while (timer.Elapsed < limit)
        {
            if ((bool)(await command.ExecuteScalarAsync())!)
            {
                return true;
            }

            await Task.Delay(25);
        }

        return false;
    }
}
