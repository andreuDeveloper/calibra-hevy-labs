namespace Calibra.Web;

/// <summary>
/// Accepts the URL form most hosts hand out (postgresql://user:pass@host/db?sslmode=require, as Neon does)
/// and turns it into the key=value form Npgsql reads. Any other string is returned as is.
/// </summary>
public static class PostgresConnection
{
    public static string Normalize(string connection)
    {
        if (!connection.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase)
            && !connection.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
            return connection;

        var uri = new Uri(connection);
        var userInfo = uri.UserInfo.Split(':', 2);
        var parts = new List<string>
        {
            $"Host={uri.Host}",
            $"Database={Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/'))}",
            $"Username={Uri.UnescapeDataString(userInfo[0])}",
        };
        if (!uri.IsDefaultPort && uri.Port > 0) parts.Add($"Port={uri.Port}");
        if (userInfo.Length > 1) parts.Add($"Password={Uri.UnescapeDataString(userInfo[1])}");

        var sslMode = "Require";
        foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = pair.Split('=', 2);
            if (kv[0].Equals("sslmode", StringComparison.OrdinalIgnoreCase) && kv.Length == 2)
                sslMode = Uri.UnescapeDataString(kv[1]) switch
                {
                    "disable" => "Disable",
                    "prefer" => "Prefer",
                    "verify-full" => "VerifyFull",
                    "verify-ca" => "VerifyCA",
                    _ => "Require",
                };
        }
        parts.Add($"SSL Mode={sslMode}");
        return string.Join(';', parts);
    }
}
