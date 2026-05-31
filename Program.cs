using Microsoft.Extensions.Options;
using ModelContextProtocol.Server;
using MySqlMcpServer.Options;
using MySqlMcpServer.Services;

var transport = ResolveTransport(args);

if (transport.Equals("http", StringComparison.OrdinalIgnoreCase))
{
    var builder = WebApplication.CreateBuilder(new WebApplicationOptions
    {
        Args = args,
        ContentRootPath = AppContext.BaseDirectory
    });
    ConfigureLocalSettings(builder.Configuration);
    builder.Host.UseWindowsService(options => options.ServiceName = "MySql MCP Server");

    ConfigureServices(builder.Services, builder.Configuration);

    builder.Services
        .AddMcpServer()
        .WithHttpTransport(options =>
        {
            var mcpOptions = builder.Configuration.GetSection("Mcp").Get<McpOptions>() ?? new McpOptions();
            options.Stateless = mcpOptions.StatelessHttp;
        })
        .WithToolsFromAssembly();

    var app = builder.Build();

    app.MapGet("/healthz", () => Results.Ok(new { status = "ok", service = "mysql-mcp-server" }));
    app.MapMcp("/mcp");

    var options = app.Services.GetRequiredService<IOptions<McpOptions>>().Value;
    await app.RunAsync(options.HttpUrl);
}
else
{
    var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
    {
        Args = args,
        ContentRootPath = AppContext.BaseDirectory
    });
    ConfigureLocalSettings(builder.Configuration);
    builder.Services.AddWindowsService(options => options.ServiceName = "MySql MCP Server");

    builder.Logging.AddConsole(options =>
    {
        options.LogToStandardErrorThreshold = LogLevel.Trace;
    });

    ConfigureServices(builder.Services, builder.Configuration);

    builder.Services
        .AddMcpServer()
        .WithStdioServerTransport()
        .WithToolsFromAssembly();

    await builder.Build().RunAsync();
}

static void ConfigureServices(IServiceCollection services, IConfiguration configuration)
{
    services.Configure<McpOptions>(configuration.GetSection("Mcp"));
    services.Configure<MySqlOptions>(configuration.GetSection("MySql"));
    services.Configure<SecurityOptions>(configuration.GetSection("Security"));
    services.Configure<EfCoreOptions>(configuration.GetSection("EfCore"));

    services.AddSingleton<SqlSafetyService>();
    services.AddSingleton<SensitiveDataMasker>();
    services.AddSingleton<MySqlConnectionFactory>();
    services.AddSingleton<MySqlSchemaService>();
    services.AddSingleton<MySqlQueryService>();
    services.AddSingleton<EfCoreInspectionService>();
}

static void ConfigureLocalSettings(ConfigurationManager configuration)
{
    configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: false);
}

static string ResolveTransport(string[] args)
{
    for (var i = 0; i < args.Length; i++)
    {
        if (args[i].Equals("--transport", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
        {
            return args[i + 1];
        }

        if (args[i].StartsWith("--transport=", StringComparison.OrdinalIgnoreCase))
        {
            return args[i]["--transport=".Length..];
        }
    }

    return Environment.GetEnvironmentVariable("MCP_TRANSPORT") ?? "stdio";
}
