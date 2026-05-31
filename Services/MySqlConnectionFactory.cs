using Microsoft.Extensions.Options;
using MySqlConnector;
using MySqlMcpServer.Options;

namespace MySqlMcpServer.Services;

public sealed class MySqlConnectionFactory(IOptions<MySqlOptions> options, SqlSafetyService safety)
{
    private readonly MySqlOptions _options = options.Value;

    public async Task<MySqlConnection> OpenAsync(string? database = null, CancellationToken cancellationToken = default)
    {
        var builder = new MySqlConnectionStringBuilder(_options.ConnectionString)
        {
            AllowUserVariables = true,
            ConnectionTimeout = (uint)Math.Max(1, _options.CommandTimeoutSeconds)
        };

        if (!string.IsNullOrWhiteSpace(database))
        {
            safety.EnsureDatabaseAllowed(database);
            builder.Database = database;
        }

        var connection = new MySqlConnection(builder.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }
}
