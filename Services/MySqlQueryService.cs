using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MySqlConnector;
using MySqlMcpServer.Models;
using MySqlMcpServer.Options;

namespace MySqlMcpServer.Services;

public sealed class MySqlQueryService(
    MySqlConnectionFactory connectionFactory,
    SqlSafetyService safety,
    SensitiveDataMasker masker,
    IOptions<MySqlOptions> options,
    IOptions<SecurityOptions> securityOptions,
    ILogger<MySqlQueryService> logger)
{
    private readonly MySqlOptions _options = options.Value;
    private readonly SecurityOptions _security = securityOptions.Value;

    public async Task<QueryResult> SampleRowsAsync(
        string database,
        string table,
        int? limit = null,
        CancellationToken cancellationToken = default)
    {
        safety.EnsureDatabaseAllowed(database);
        safety.EnsureTableAllowed(table);

        var actualLimit = safety.ClampLimit(limit);
        var sql = $"SELECT * FROM {safety.QuoteIdentifier(database)}.{safety.QuoteIdentifier(table)} LIMIT @limit";
        return await ExecuteReaderAsync(database, sql, actualLimit, cancellationToken);
    }

    public async Task<QueryResult> ExecuteReadOnlyQueryAsync(
        string database,
        string sql,
        int? limit = null,
        CancellationToken cancellationToken = default)
    {
        safety.EnsureDatabaseAllowed(database);
        var safeSql = safety.EnsureReadOnlySql(sql);
        var actualLimit = safety.ClampLimit(limit);

        var verb = GetLeadingVerb(safeSql);
        var executableSql = verb is "SELECT" or "WITH"
            ? $"SELECT * FROM ({safeSql}) AS mcp_limited_result LIMIT @limit"
            : safeSql;

        return await ExecuteReaderAsync(database, executableSql, actualLimit, cancellationToken);
    }

    public async Task<QueryResult> ExplainQueryAsync(
        string database,
        string sql,
        CancellationToken cancellationToken = default)
    {
        safety.EnsureDatabaseAllowed(database);
        var safeSql = safety.EnsureReadOnlySql(sql);
        var verb = GetLeadingVerb(safeSql);
        var explainSql = verb == "EXPLAIN" ? safeSql : $"EXPLAIN {safeSql}";
        return await ExecuteReaderAsync(database, explainSql, safety.ClampLimit(100), cancellationToken);
    }

    private async Task<QueryResult> ExecuteReaderAsync(
        string database,
        string sql,
        int limit,
        CancellationToken cancellationToken)
    {
        if (_security.LogQueries)
        {
            logger.LogInformation("Executing read-only MySQL query against {Database}: {Sql}", database, sql);
        }

        await using var connection = await connectionFactory.OpenAsync(database, cancellationToken);
        await using var command = new MySqlCommand(sql, connection)
        {
            CommandTimeout = Math.Max(1, _options.CommandTimeoutSeconds)
        };

        if (sql.Contains("@limit", StringComparison.OrdinalIgnoreCase))
        {
            command.Parameters.AddWithValue("@limit", limit);
        }

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var columns = Enumerable.Range(0, reader.FieldCount).Select(reader.GetName).ToArray();
        var rows = new List<IReadOnlyDictionary<string, object?>>();

        while (rows.Count < limit && await reader.ReadAsync(cancellationToken))
        {
            var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            foreach (var column in columns)
            {
                var ordinal = reader.GetOrdinal(column);
                var value = reader.IsDBNull(ordinal) ? null : reader.GetValue(ordinal);
                row[column] = masker.MaskIfNeeded(column, NormalizeValue(value));
            }

            rows.Add(row);
        }

        return new QueryResult(columns, rows, rows.Count, limit);
    }

    private static string GetLeadingVerb(string sql)
    {
        var span = sql.AsSpan().TrimStart();
        var length = 0;
        while (length < span.Length && char.IsLetter(span[length]))
        {
            length++;
        }

        return span[..length].ToString().ToUpperInvariant();
    }

    private static object? NormalizeValue(object? value) => value switch
    {
        null => null,
        byte[] bytes => Convert.ToBase64String(bytes),
        DateTime dateTime => dateTime,
        DateOnly dateOnly => dateOnly.ToString("O"),
        TimeOnly timeOnly => timeOnly.ToString("O"),
        _ => value
    };
}
