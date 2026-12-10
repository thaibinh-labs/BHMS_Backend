using System.Data.Common;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace BHMS_Backend.Infrastructure.IntegrationTests.Data;

/// <summary>
/// Counts the SQL commands a request sends, so a test can hold a request to its query budget.
/// Build the context with <see cref="CreateContext"/> and read <see cref="Commands"/> afterwards.
/// </summary>
internal sealed class QueryBudget : DbCommandInterceptor
{
    private readonly List<string> _sql = [];
    private readonly List<NpgsqlParameter[]> _parameters = [];
    private NpgsqlParameter[] _lastParameters = [];

    public int Commands => _sql.Count;

    public IReadOnlyList<string> Sql => _sql;

    public void Reset()
    {
        _sql.Clear();
        _parameters.Clear();
    }

    /// <summary>The execution plan of every query counted since the last reset.</summary>
    public async Task<IReadOnlyList<string>> ExplainAllAsync(string connectionString)
    {
        var plans = new List<string>();
        for (var index = 0; index < _sql.Count; index++)
        {
            if (_sql[index].StartsWith("SET ", StringComparison.Ordinal))
            {
                continue;
            }
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand(
                "EXPLAIN (ANALYZE, BUFFERS, FORMAT JSON) " + _sql[index],
                connection
            );
            command.Parameters.AddRange(
                _parameters[index]
                    .Select(parameter => new NpgsqlParameter(
                        parameter.ParameterName,
                        parameter.NpgsqlDbType
                    )
                    {
                        Value = parameter.Value,
                    })
                    .ToArray()
            );
            plans.Add((string)(await command.ExecuteScalarAsync())!);
        }
        return plans;
    }

    /// <summary>The execution plan of the last query counted, run again with its parameters.</summary>
    public async Task<string> ExplainLastAsync(string connectionString)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "EXPLAIN (ANALYZE, BUFFERS, FORMAT JSON) " + _sql[^1],
            connection
        );
        command.Parameters.AddRange(_lastParameters);
        return (string)(await command.ExecuteScalarAsync())!;
    }

    public ApplicationDbContext CreateContext(string connectionString) =>
        new(
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql(connectionString)
                .AddInterceptors(this)
                .Options
        );

    public override InterceptionResult<DbDataReader> ReaderExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result
    )
    {
        Record(command);
        return result;
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default
    )
    {
        Record(command);
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<int> NonQueryExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result
    )
    {
        Record(command);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default
    )
    {
        Record(command);
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<object> ScalarExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<object> result
    )
    {
        Record(command);
        return result;
    }

    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<object> result,
        CancellationToken cancellationToken = default
    )
    {
        Record(command);
        return ValueTask.FromResult(result);
    }

    private void Record(DbCommand command)
    {
        _sql.Add(command.CommandText);
        _lastParameters =
        [
            .. command
                .Parameters.Cast<NpgsqlParameter>()
                .Select(parameter => new NpgsqlParameter(
                    parameter.ParameterName,
                    parameter.NpgsqlDbType
                )
                {
                    Value = parameter.Value,
                }),
        ];
        _parameters.Add(_lastParameters);
    }
}
