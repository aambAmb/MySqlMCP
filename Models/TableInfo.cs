namespace MySqlMcpServer.Models;

public sealed record TableInfo(
    string Database,
    string Name,
    string Type,
    string? Engine,
    long? Rows,
    long? DataLength,
    long? IndexLength,
    DateTime? CreatedAt,
    DateTime? UpdatedAt);
