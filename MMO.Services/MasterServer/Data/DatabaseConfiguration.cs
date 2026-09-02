using Npgsql;
using MMO.Core.Configuration;

namespace MMO.MasterServer.Data;

public static class DatabaseConfiguration
{
    public static void LoadLocalEnvironment()
    {
        LocalEnvironment.LoadFromNearestFile();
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

}
