using Microsoft.Extensions.Options;
using MySqlMcpServer.Options;

namespace MySqlMcpServer.Services;

public sealed class SensitiveDataMasker(IOptions<SecurityOptions> options)
{
    private readonly SecurityOptions _options = options.Value;

    public object? MaskIfNeeded(string columnName, object? value)
    {
        if (!_options.MaskSensitiveFields || value is null)
        {
            return value;
        }

        var sensitive = _options.SensitiveFieldPatterns.Any(pattern =>
            columnName.Contains(pattern, StringComparison.OrdinalIgnoreCase));

        return sensitive ? "***MASKED***" : value;
    }
}
