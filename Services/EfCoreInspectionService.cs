using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using MySqlMcpServer.Models;
using MySqlMcpServer.Options;

namespace MySqlMcpServer.Services;

public sealed class EfCoreInspectionService(IOptions<EfCoreOptions> options)
{
    private static readonly Regex DbContextRegex = new(@"\bclass\s+(?<name>[A-Za-z_][A-Za-z0-9_]*)\s*:\s*DbContext\b", RegexOptions.Compiled);
    private static readonly Regex DbSetRegex = new(@"\bDbSet\s*<\s*(?<entity>[A-Za-z_][A-Za-z0-9_]*)\s*>\s+(?<name>[A-Za-z_][A-Za-z0-9_]*)", RegexOptions.Compiled);

    private readonly EfCoreOptions _options = options.Value;

    public Task<EfInspectionResult> InspectAsync(string? projectPath = null, CancellationToken cancellationToken = default)
    {
        var path = ResolveProjectPath(projectPath);
        if (!Directory.Exists(path))
        {
            throw new DirectoryNotFoundException($"EF project path does not exist: {path}");
        }

        var files = Directory.EnumerateFiles(path, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        cancellationToken.ThrowIfCancellationRequested();

        var contexts = new SortedSet<string>(StringComparer.Ordinal);
        var dbSets = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            foreach (Match match in DbContextRegex.Matches(text))
            {
                contexts.Add(match.Groups["name"].Value);
            }

            foreach (Match match in DbSetRegex.Matches(text))
            {
                dbSets.Add($"{match.Groups["name"].Value}: {match.Groups["entity"].Value}");
            }
        }

        var migrations = Directory.EnumerateFiles(path, "*.cs", SearchOption.AllDirectories)
            .Where(file => file.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .Select(file => Path.GetRelativePath(path, file))
            .Order(StringComparer.Ordinal)
            .ToArray();

        return Task.FromResult(new EfInspectionResult(path, contexts.ToArray(), dbSets.ToArray(), migrations));
    }

    public string GenerateScaffoldCommand(
        string? projectPath = null,
        string? startupProjectPath = null,
        string? dbContextName = null,
        string? outputDir = "Data/Entities")
    {
        var project = ResolveProjectPath(projectPath);
        var startupProject = string.IsNullOrWhiteSpace(startupProjectPath)
            ? ResolveStartupProjectPath()
            : Path.GetFullPath(startupProjectPath);
        var contextName = string.IsNullOrWhiteSpace(dbContextName) ? _options.DbContextName : dbContextName;
        var contextArg = string.IsNullOrWhiteSpace(contextName) ? "" : $" --context {Quote(contextName)}";

        return string.Join(" ", new[]
        {
            "dotnet ef dbcontext scaffold",
            "\"Name=ConnectionStrings:Default\"",
            Quote(_options.Provider),
            "--project",
            Quote(project),
            "--startup-project",
            Quote(startupProject),
            "--output-dir",
            Quote(outputDir ?? "Data/Entities"),
            "--use-database-names",
            "--no-onconfiguring",
            contextArg
        }.Where(part => !string.IsNullOrWhiteSpace(part)));
    }

    private string ResolveProjectPath(string? projectPath)
    {
        var path = string.IsNullOrWhiteSpace(projectPath) ? _options.ProjectPath : projectPath;
        return string.IsNullOrWhiteSpace(path) ? Directory.GetCurrentDirectory() : Path.GetFullPath(path);
    }

    private string ResolveStartupProjectPath()
    {
        return string.IsNullOrWhiteSpace(_options.StartupProjectPath)
            ? ResolveProjectPath(null)
            : Path.GetFullPath(_options.StartupProjectPath);
    }

    private static string Quote(string value) => $"\"{value.Replace("\"", "\\\"")}\"";
}
