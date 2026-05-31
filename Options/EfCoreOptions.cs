namespace MySqlMcpServer.Options;

public sealed class EfCoreOptions
{
    public string ProjectPath { get; init; } = "";
    public string StartupProjectPath { get; init; } = "";
    public string DbContextName { get; init; } = "";
    public string Provider { get; init; } = "Pomelo.EntityFrameworkCore.MySql";
}
