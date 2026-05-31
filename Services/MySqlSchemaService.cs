using MySqlConnector;
using MySqlMcpServer.Models;

namespace MySqlMcpServer.Services;

public sealed class MySqlSchemaService(MySqlConnectionFactory connectionFactory, SqlSafetyService safety)
{
    public async Task<bool> PingAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await connectionFactory.OpenAsync(cancellationToken: cancellationToken);
        await using var command = new MySqlCommand("SELECT 1", connection);
        var result = await command.ExecuteScalarAsync(cancellationToken);
        return Convert.ToInt32(result) == 1;
    }

    public async Task<IReadOnlyList<DatabaseInfo>> ListDatabasesAsync(CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT SCHEMA_NAME
            FROM information_schema.SCHEMATA
            WHERE SCHEMA_NAME NOT IN ('information_schema', 'performance_schema', 'mysql', 'sys')
            ORDER BY SCHEMA_NAME
            """;

        await using var connection = await connectionFactory.OpenAsync(cancellationToken: cancellationToken);
        await using var command = new MySqlCommand(sql, connection);
        var databases = new List<DatabaseInfo>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var database = reader.GetString(0);
            try
            {
                safety.EnsureDatabaseAllowed(database);
                databases.Add(new DatabaseInfo(database));
            }
            catch (UnauthorizedAccessException)
            {
                // Hide databases outside the allowlist.
            }
        }

        return databases;
    }

    public async Task<IReadOnlyList<TableInfo>> ListTablesAsync(string database, CancellationToken cancellationToken = default)
    {
        safety.EnsureDatabaseAllowed(database);

        const string sql = """
            SELECT TABLE_SCHEMA, TABLE_NAME, TABLE_TYPE, ENGINE, TABLE_ROWS, DATA_LENGTH, INDEX_LENGTH, CREATE_TIME, UPDATE_TIME
            FROM information_schema.TABLES
            WHERE TABLE_SCHEMA = @database
            ORDER BY TABLE_NAME
            """;

        await using var connection = await connectionFactory.OpenAsync(database, cancellationToken);
        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@database", database);

        var tables = new List<TableInfo>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var tableName = reader.GetString("TABLE_NAME");
            try
            {
                safety.EnsureTableAllowed(tableName);
                tables.Add(new TableInfo(
                    reader.GetString("TABLE_SCHEMA"),
                    tableName,
                    reader.GetString("TABLE_TYPE"),
                    reader["ENGINE"] as string,
                    ReadNullableInt64(reader, "TABLE_ROWS"),
                    ReadNullableInt64(reader, "DATA_LENGTH"),
                    ReadNullableInt64(reader, "INDEX_LENGTH"),
                    ReadNullableDateTime(reader, "CREATE_TIME"),
                    ReadNullableDateTime(reader, "UPDATE_TIME")));
            }
            catch (UnauthorizedAccessException)
            {
                // Hide blocked tables.
            }
        }

        return tables;
    }

    public async Task<IReadOnlyList<ColumnInfo>> DescribeTableAsync(
        string database,
        string table,
        CancellationToken cancellationToken = default)
    {
        safety.EnsureDatabaseAllowed(database);
        safety.EnsureTableAllowed(table);

        const string sql = """
            SELECT COLUMN_NAME, DATA_TYPE, COLUMN_TYPE, IS_NULLABLE, COLUMN_DEFAULT, COLUMN_KEY, EXTRA,
                   CHARACTER_MAXIMUM_LENGTH, NUMERIC_PRECISION, NUMERIC_SCALE, ORDINAL_POSITION
            FROM information_schema.COLUMNS
            WHERE TABLE_SCHEMA = @database AND TABLE_NAME = @table
            ORDER BY ORDINAL_POSITION
            """;

        await using var connection = await connectionFactory.OpenAsync(database, cancellationToken);
        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@database", database);
        command.Parameters.AddWithValue("@table", table);

        var columns = new List<ColumnInfo>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            columns.Add(new ColumnInfo(
                reader.GetString("COLUMN_NAME"),
                reader.GetString("DATA_TYPE"),
                reader.GetString("COLUMN_TYPE"),
                string.Equals(reader.GetString("IS_NULLABLE"), "YES", StringComparison.OrdinalIgnoreCase),
                reader["COLUMN_DEFAULT"] as string,
                reader["COLUMN_KEY"] as string,
                reader["EXTRA"] as string,
                ReadNullableInt32(reader, "CHARACTER_MAXIMUM_LENGTH"),
                ReadNullableInt32(reader, "NUMERIC_PRECISION"),
                ReadNullableInt32(reader, "NUMERIC_SCALE"),
                reader.GetInt32("ORDINAL_POSITION")));
        }

        return columns;
    }

    public async Task<IReadOnlyList<IndexInfo>> GetIndexesAsync(
        string database,
        string table,
        CancellationToken cancellationToken = default)
    {
        safety.EnsureDatabaseAllowed(database);
        safety.EnsureTableAllowed(table);

        const string sql = """
            SELECT INDEX_NAME, NON_UNIQUE, COLUMN_NAME, SEQ_IN_INDEX, INDEX_TYPE
            FROM information_schema.STATISTICS
            WHERE TABLE_SCHEMA = @database AND TABLE_NAME = @table
            ORDER BY INDEX_NAME, SEQ_IN_INDEX
            """;

        await using var connection = await connectionFactory.OpenAsync(database, cancellationToken);
        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@database", database);
        command.Parameters.AddWithValue("@table", table);

        var indexes = new List<IndexInfo>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            indexes.Add(new IndexInfo(
                reader.GetString("INDEX_NAME"),
                reader.GetInt32("NON_UNIQUE") == 0,
                reader.GetString("COLUMN_NAME"),
                reader.GetInt32("SEQ_IN_INDEX"),
                reader["INDEX_TYPE"] as string));
        }

        return indexes;
    }

    public async Task<IReadOnlyList<ForeignKeyInfo>> GetRelationshipsAsync(
        string database,
        string? table = null,
        CancellationToken cancellationToken = default)
    {
        safety.EnsureDatabaseAllowed(database);
        if (!string.IsNullOrWhiteSpace(table))
        {
            safety.EnsureTableAllowed(table);
        }

        var sql = """
            SELECT kcu.CONSTRAINT_NAME, kcu.TABLE_NAME, kcu.COLUMN_NAME,
                   kcu.REFERENCED_TABLE_NAME, kcu.REFERENCED_COLUMN_NAME,
                   rc.UPDATE_RULE, rc.DELETE_RULE
            FROM information_schema.KEY_COLUMN_USAGE kcu
            JOIN information_schema.REFERENTIAL_CONSTRAINTS rc
              ON rc.CONSTRAINT_SCHEMA = kcu.CONSTRAINT_SCHEMA
             AND rc.CONSTRAINT_NAME = kcu.CONSTRAINT_NAME
            WHERE kcu.TABLE_SCHEMA = @database
              AND kcu.REFERENCED_TABLE_NAME IS NOT NULL
            """;

        if (!string.IsNullOrWhiteSpace(table))
        {
            sql += " AND kcu.TABLE_NAME = @table";
        }

        sql += " ORDER BY kcu.TABLE_NAME, kcu.CONSTRAINT_NAME, kcu.ORDINAL_POSITION";

        await using var connection = await connectionFactory.OpenAsync(database, cancellationToken);
        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@database", database);
        if (!string.IsNullOrWhiteSpace(table))
        {
            command.Parameters.AddWithValue("@table", table);
        }

        var relationships = new List<ForeignKeyInfo>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            relationships.Add(new ForeignKeyInfo(
                reader.GetString("CONSTRAINT_NAME"),
                reader.GetString("TABLE_NAME"),
                reader.GetString("COLUMN_NAME"),
                reader.GetString("REFERENCED_TABLE_NAME"),
                reader.GetString("REFERENCED_COLUMN_NAME"),
                reader.GetString("UPDATE_RULE"),
                reader.GetString("DELETE_RULE")));
        }

        return relationships;
    }

    private static long? ReadNullableInt64(MySqlDataReader reader, string name) =>
        reader.IsDBNull(reader.GetOrdinal(name)) ? null : reader.GetInt64(name);

    private static int? ReadNullableInt32(MySqlDataReader reader, string name) =>
        reader.IsDBNull(reader.GetOrdinal(name)) ? null : Convert.ToInt32(reader[name]);

    private static DateTime? ReadNullableDateTime(MySqlDataReader reader, string name) =>
        reader.IsDBNull(reader.GetOrdinal(name)) ? null : reader.GetDateTime(name);
}
