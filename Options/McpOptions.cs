namespace MySqlMcpServer.Options;

public sealed class McpOptions
{
    public string Transport { get; init; } = "stdio";
    public string HttpUrl { get; init; } = "http://localhost:3125";
    public bool StatelessHttp { get; init; } = true;
}
