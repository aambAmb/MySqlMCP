namespace MySqlMcpServer.Options;

public sealed class MySqlOptions
{
    public string ConnectionString { get; init; } = "";
    public string DefaultDatabase { get; init; } = "";
    public int CommandTimeoutSeconds { get; init; } = 30;
    public int MaxRows { get; init; } = 100;
    public bool AllowWrite { get; init; }
    public bool AllowSchemaChanges { get; init; }
}
