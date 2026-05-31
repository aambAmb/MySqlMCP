namespace MySqlMcpServer.Models;

public sealed record ColumnInfo(
    string Name,
    string DataType,
    string ColumnType,
    bool IsNullable,
    string? DefaultValue,
    string? Key,
    string? Extra,
    int? MaxLength,
    int? NumericPrecision,
    int? NumericScale,
    int OrdinalPosition);
