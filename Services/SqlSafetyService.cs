using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using MySqlMcpServer.Options;

namespace MySqlMcpServer.Services;

public sealed class SqlSafetyService(IOptions<MySqlOptions> mysqlOptions, IOptions<SecurityOptions> securityOptions)
{
    private static readonly Regex LeadingVerbRegex = new(@"^\s*(?<verb>[a-zA-Z]+)", RegexOptions.Compiled);
    private static readonly Regex ForbiddenReadOnlyRegex = new(
        @"\b(insert|update|delete|replace|drop|truncate|alter|create|rename|grant|revoke|call|load|outfile|infile|set)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly MySqlOptions _mysql = mysqlOptions.Value;
    private readonly SecurityOptions _security = securityOptions.Value;

    public int ClampLimit(int? requestedLimit)
    {
        var maxRows = Math.Max(1, _mysql.MaxRows);
        return Math.Clamp(requestedLimit.GetValueOrDefault(maxRows), 1, maxRows);
    }

    public void EnsureDatabaseAllowed(string database)
    {
        if (string.IsNullOrWhiteSpace(database))
        {
            throw new InvalidOperationException("Database name is required.");
        }

        if (_security.AllowedDatabases.Length == 0)
        {
            return;
        }

        if (!_security.AllowedDatabases.Contains(database, StringComparer.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException($"Database '{database}' is not in Security:AllowedDatabases.");
        }
    }

    public void EnsureTableAllowed(string tableName)
    {
        if (_security.BlockedTables.Contains(tableName, StringComparer.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException($"Table '{tableName}' is blocked by Security:BlockedTables.");
        }
    }

    public string EnsureReadOnlySql(string sql)
    {
        if (string.IsNullOrWhiteSpace(sql))
        {
            throw new InvalidOperationException("SQL query is required.");
        }

        var normalized = sql.Trim();
        if (normalized.Contains(';'))
        {
            throw new UnauthorizedAccessException("Multi-statement SQL is not allowed.");
        }

        if (normalized.Contains("--", StringComparison.Ordinal) ||
            normalized.Contains("/*", StringComparison.Ordinal) ||
            normalized.Contains("*/", StringComparison.Ordinal))
        {
            throw new UnauthorizedAccessException("SQL comments are not allowed in tool input.");
        }

        var match = LeadingVerbRegex.Match(normalized);
        var verb = match.Success ? match.Groups["verb"].Value.ToUpperInvariant() : "";
        var allowed = verb is "SELECT" or "WITH" or "SHOW" or "DESCRIBE" or "DESC" or "EXPLAIN";
        if (!allowed)
        {
            throw new UnauthorizedAccessException("Only read-only SQL is allowed.");
        }

        if (ForbiddenReadOnlyRegex.IsMatch(normalized))
        {
            throw new UnauthorizedAccessException("The SQL query contains a forbidden keyword.");
        }

        return normalized;
    }

    public string QuoteIdentifier(string identifier)
    {
        if (string.IsNullOrWhiteSpace(identifier))
        {
            throw new InvalidOperationException("Identifier is required.");
        }

        if (identifier.Any(c => !(char.IsLetterOrDigit(c) || c == '_' || c == '$')))
        {
            throw new InvalidOperationException($"Identifier '{identifier}' contains unsupported characters.");
        }

        return $"`{identifier.Replace("`", "``")}`";
    }
}
