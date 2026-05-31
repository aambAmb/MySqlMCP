namespace MySqlMcpServer.Models;

public sealed record IndexInfo(
    string Name,
    bool IsUnique,
    string ColumnName,
    int Sequence,
    string? IndexType);
