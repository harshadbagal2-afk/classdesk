namespace ClassDesk.Api.Services;

/// <summary>
/// Lightweight .env file loader (no extra NuGet dependency).
/// Searches the current directory and parent directories up to the repository root so `neon init`'s
/// `.env` file (`DATABASE_URL`, etc.) is loaded automatically regardless of which subfolder `dotnet run` starts in.
/// Never overwrites environment variables already set in the shell or hosting environment.
/// </summary>
public static class DotEnvLoader
{
    public static void LoadIfPresent()
    {
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var roots = new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory };

        foreach (var start in roots)
        {
            var dir = new DirectoryInfo(start);
            for (var depth = 0; depth < 6 && dir is not null; depth++, dir = dir.Parent)
            {
                if (!visited.Add(dir.FullName)) continue;

                // Prefer .env.local then .env (first one wins for each key since we never overwrite).
                foreach (var fileName in new[] { ".env.local", ".env" })
                {
                    var path = Path.Combine(dir.FullName, fileName);
                    if (File.Exists(path))
                        LoadFile(path);
                }

                // Stop climbing once we reach the workspace root containing backend/ and admin-web/.
                if (Directory.Exists(Path.Combine(dir.FullName, "backend")) &&
                    Directory.Exists(Path.Combine(dir.FullName, "admin-web")))
                {
                    break;
                }
            }
        }
    }

    private static void LoadFile(string path)
    {
        foreach (var rawLine in File.ReadAllLines(path))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            if (line.StartsWith("export ", StringComparison.Ordinal))
                line = line[7..].TrimStart();

            var eq = line.IndexOf('=');
            if (eq <= 0) continue;

            var key = line[..eq].Trim();
            if (key.Length == 0) continue;

            // Do not overwrite already-configured shell/hosting environment variables.
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable(key)))
                continue;

            var value = line[(eq + 1)..].Trim();
            if (value.Length >= 2 &&
                ((value[0] == '"' && value[^1] == '"') || (value[0] == '\'' && value[^1] == '\'')))
            {
                value = value[1..^1];
            }

            Environment.SetEnvironmentVariable(key, value);
        }
    }
}
