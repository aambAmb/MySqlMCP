namespace MySqlMcpServer.Models;

public sealed record ForeignKeyInfo(
    string ConstraintName,
    string TableName,
    string ColumnName,
    string ReferencedTableName,
    string ReferencedColumnName,
    string UpdateRule,
    string DeleteRule);
