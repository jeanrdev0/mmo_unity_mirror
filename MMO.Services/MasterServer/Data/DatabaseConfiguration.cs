using Npgsql;

namespace MMO.MasterServer.Data;

public static class DatabaseConfiguration
{
    public static void LoadLocalEnvironment()
    {
        string? directory = Directory.GetCurrentDirectory();

        while (directory is not null)
        {
            string path = Path.Combine(directory, ".env");
            if (File.Exists(path))
            {
                LoadEnvironmentFile(path);
                return;
            }

            directory = Directory.GetParent(directory)?.FullName;
        }
    }

    public static string GetConnectionString()
    {
        string? configured = Environment.GetEnvironmentVariable("MMO_DB_CONNECTION");
        if (!string.IsNullOrWhiteSpace(configured)) return configured;

        string database = GetRequired("POSTGRES_DB");
        string username = GetRequired("POSTGRES_USER");
        string password = GetRequired("POSTGRES_PASSWORD");
        string host = Environment.GetEnvironmentVariable("POSTGRES_HOST") ?? "localhost";
        string portValue = Environment.GetEnvironmentVariable("POSTGRES_PORT") ?? "5432";

        if (!int.TryParse(portValue, out int port) || port is <= 0 or > ushort.MaxValue)
            throw new InvalidOperationException("POSTGRES_PORT must be a valid TCP port.");

        return new NpgsqlConnectionStringBuilder
        {
            Host = host,
            Port = port,
            Database = database,
            Username = username,
            Password = password,
            Pooling = true
        }.ConnectionString;
    }

    private static string GetRequired(string name)
    {
        string? value = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrWhiteSpace(value)
            ? throw new InvalidOperationException($"Environment variable {name} is required.")
            : value;
    }

    private static void LoadEnvironmentFile(string path)
    {
        foreach (string rawLine in File.ReadLines(path))
        {
            string line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;

            int separator = line.IndexOf('=');
            if (separator <= 0) continue;

            string name = line[..separator].Trim();
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable(name))) continue;

            string value = line[(separator + 1)..].Trim();
            if (value.Length >= 2 && ((value[0] == '"' && value[^1] == '"') || (value[0] == '\'' && value[^1] == '\'')))
                value = value[1..^1];

            Environment.SetEnvironmentVariable(name, value);
        }
    }
}
