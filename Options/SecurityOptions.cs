namespace MySqlMcpServer.Options;

public sealed class SecurityOptions
{
    public string[] AllowedDatabases { get; init; } = [];
    public string[] BlockedTables { get; init; } = [];
    public bool RequireConfirmationForWrite { get; init; } = true;
    public bool LogQueries { get; init; } = true;
    public bool MaskSensitiveFields { get; init; } = true;
    public string[] SensitiveFieldPatterns { get; init; } =
    [
        "password",
        "token",
        "secret",
        "apikey",
        "api_key"
    ];
}
