using Npgsql;

namespace ClassDesk.Infrastructure.Persistence;

/// <summary>
/// Normalizes PostgreSQL connection strings so ClassDesk accepts both standard Npgsql key-value strings
/// ("Host=...;Database=...;Username=...;Password=...") and Neon/cloud PostgreSQL URIs
/// ("postgresql://user:pass@ep-xxx-pooler.ap-southeast-1.aws.neon.tech/neondb?sslmode=require").
/// Applies serverless-friendly defaults so Neon computes scale to zero cleanly when idle.
/// </summary>
public static class PostgresConnectionStringHelper
{
    public static bool IsPostgresUri(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        (value.TrimStart().StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) ||
         value.TrimStart().StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase));

    public static string Normalize(string rawConnectionString)
    {
        if (string.IsNullOrWhiteSpace(rawConnectionString))
            throw new InvalidOperationException("PostgreSQL connection string is empty. Set ConnectionStrings:DefaultConnection or DATABASE_URL.");

        var trimmed = rawConnectionString.Trim();
        var builder = IsPostgresUri(trimmed)
            ? ParseUri(trimmed)
            : new NpgsqlConnectionStringBuilder(trimmed);

        var isNeonHost = builder.Host?.EndsWith(".neon.tech", StringComparison.OrdinalIgnoreCase) == true;

        // Neon requires TLS; default to Require when omitted on Neon hosts.
        if (isNeonHost && builder.SslMode == SslMode.Prefer)
            builder.SslMode = SslMode.Require;

        // Serverless-friendly connection pool tuning: release idle pooled sockets quickly so Neon can auto-suspend after 5 min.
        if (!trimmed.Contains("Connection Idle Lifetime", StringComparison.OrdinalIgnoreCase) &&
            !trimmed.Contains("ConnectionIdleLifetime", StringComparison.OrdinalIgnoreCase))
        {
            builder.ConnectionIdleLifetime = 60;
        }

        if (!trimmed.Contains("Timeout=", StringComparison.OrdinalIgnoreCase))
            builder.Timeout = 30;

        if (!trimmed.Contains("Command Timeout", StringComparison.OrdinalIgnoreCase) &&
            !trimmed.Contains("CommandTimeout", StringComparison.OrdinalIgnoreCase))
        {
            builder.CommandTimeout = 30;
        }

        if (isNeonHost && builder.MaxPoolSize > 25)
            builder.MaxPoolSize = 20;

        return builder.ConnectionString;
    }

    private static NpgsqlConnectionStringBuilder ParseUri(string uriString)
    {
        if (!Uri.TryCreate(uriString, UriKind.Absolute, out var uri))
            throw new InvalidOperationException("Invalid PostgreSQL URI format in connection string.");

        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : 5432,
            Database = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/'))
        };

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            var sep = uri.UserInfo.IndexOf(':');
            if (sep >= 0)
            {
                builder.Username = Uri.UnescapeDataString(uri.UserInfo[..sep]);
                builder.Password = Uri.UnescapeDataString(uri.UserInfo[(sep + 1)..]);
            }
            else
            {
                builder.Username = Uri.UnescapeDataString(uri.UserInfo);
            }
        }

        if (!string.IsNullOrEmpty(uri.Query))
        {
            var pairs = uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries);
            foreach (var pair in pairs)
            {
                var eq = pair.IndexOf('=');
                if (eq <= 0) continue;
                var key = Uri.UnescapeDataString(pair[..eq]).Trim().ToLowerInvariant();
                var val = Uri.UnescapeDataString(pair[(eq + 1)..]).Trim();

                switch (key)
                {
                    case "sslmode":
                        builder.SslMode = val.ToLowerInvariant() switch
                        {
                            "disable" => SslMode.Disable,
                            "allow" => SslMode.Allow,
                            "prefer" => SslMode.Prefer,
                            "require" => SslMode.Require,
                            "verify-ca" => SslMode.VerifyCA,
                            "verify-full" => SslMode.VerifyFull,
                            _ => SslMode.Require
                        };
                        break;
                    case "channel_binding":
                        builder.ChannelBinding = val.ToLowerInvariant() switch
                        {
                            "disable" => ChannelBinding.Disable,
                            "prefer" => ChannelBinding.Prefer,
                            "require" => ChannelBinding.Require,
                            _ => ChannelBinding.Prefer
                        };
                        break;
                    case "options":
                        builder.Options = val;
                        break;
                    case "application_name":
                        builder.ApplicationName = val;
                        break;
                }
            }
        }

        return builder;
    }
}
