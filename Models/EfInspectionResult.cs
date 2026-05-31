namespace MySqlMcpServer.Models;

public sealed record EfInspectionResult(
    string ProjectPath,
    IReadOnlyList<string> DbContextCandidates,
    IReadOnlyList<string> DbSetCandidates,
    IReadOnlyList<string> MigrationFiles);
