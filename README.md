# MySql MCP Server

MCP server for safe MySQL database inspection from MCP clients and .NET/EF Core projects.

## Modes

- `stdio` is the default and is the best mode for local MCP clients. The client starts this executable as a child process and communicates over stdin/stdout.
- `http` exposes Streamable HTTP on `/mcp` and is the right mode for Windows Service or shared local access. The health endpoint is `/healthz`.

## Security defaults

- Read-only tools only.
- Database allowlist through `Security:AllowedDatabases`.
- Blocked table list through `Security:BlockedTables`.
- `MySql:MaxRows` caps query and sample output.
- Multi-statement SQL, SQL comments, and write/schema keywords are rejected by `mysql_query_readonly`.
- Sensitive columns matching `password`, `token`, `secret`, `api_key`, and similar patterns are masked.
- HTTP mode defaults to loopback `AllowedHosts`. Do not set it to `*` for local use.

Use a dedicated MySQL user with read-only grants:

```sql
CREATE USER 'mcp_reader'@'localhost' IDENTIFIED BY 'strong-password';
GRANT SELECT, SHOW VIEW ON example_db.* TO 'mcp_reader'@'localhost';
FLUSH PRIVILEGES;
```

## Configuration

Keep `appsettings.json` safe for source control. Put real local credentials in `appsettings.Local.json`
next to the executable or override with environment variables:

```json
{
  "MySql": {
    "ConnectionString": "Server=localhost;Port=3306;Database=example_db;User ID=mcp_reader;Password=change-me;",
    "DefaultDatabase": "example_db",
    "CommandTimeoutSeconds": 30,
    "MaxRows": 100,
    "AllowWrite": false,
    "AllowSchemaChanges": false
  },
  "Security": {
    "AllowedDatabases": [ "example_db" ],
    "BlockedTables": [],
    "MaskSensitiveFields": true
  }
}
```

Environment variable example:

```powershell
$env:MySql__ConnectionString="Server=localhost;Port=3306;Database=example_db;User ID=mcp_reader;Password=strong-password;"
$env:Security__AllowedDatabases__0="example_db"
```

Local override example:

```powershell
Copy-Item appsettings.Local.example.json appsettings.Local.json
```

`appsettings.Local.json` is ignored by git and is loaded after `appsettings.json`.
During publish, repo `appsettings*.json` files are not copied, so an existing production
`C:\MySqlMcp\bin\appsettings.json` will not be overwritten.

## Run

Stdio mode:

```powershell
dotnet run --project . -- --transport stdio
```

HTTP mode:

```powershell
dotnet run --project . -- --transport http
```

Then check:

```powershell
Invoke-RestMethod http://localhost:3125/healthz
```

## Windows Service

Publish first:

```powershell
dotnet publish -c Release -r win-x64 --self-contained false
```

Create the service in HTTP mode:

```powershell
sc.exe create MySqlMcpServer binPath= "\"D:\Projects\NET\MySqlMCP\bin\Release\net8.0\win-x64\publish\MySqlMcpServer.exe\" --transport http" start= demand
sc.exe start MySqlMcpServer
```

For an MCP client that expects stdio, prefer running the executable directly instead of Windows Service.

## MCP client config example

```json
{
  "mcpServers": {
    "mysql": {
      "command": "dotnet",
      "args": [
        "run",
        "--project",
        "D:\\Projects\\NET\\MySqlMCP",
        "--",
        "--transport",
        "stdio"
      ],
      "env": {
        "MySql__ConnectionString": "Server=localhost;Port=3306;Database=example_db;User ID=mcp_reader;Password=strong-password;",
        "Security__AllowedDatabases__0": "example_db"
      }
    }
  }
}
```

## Initial tools

- `mysql_ping`
- `mysql_list_databases`
- `mysql_list_tables`
- `mysql_describe_table`
- `mysql_get_indexes`
- `mysql_get_relationships`
- `mysql_sample_rows`
- `mysql_query_readonly`
- `mysql_explain_query`
- `ef_inspect_project`
- `ef_generate_scaffold_command`

The EF tools inspect project files and generate commands only. They do not apply migrations or write generated EF files.
