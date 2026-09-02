namespace MMO.Core.Configuration;

public static class LocalEnvironment
{
    public static void LoadFromNearestFile()
    {
        string? directory = Directory.GetCurrentDirectory();

        while (directory is not null)
        {
            string path = Path.Combine(directory, ".env");
            if (File.Exists(path))
            {
                LoadFile(path);
                return;
            }

            directory = Directory.GetParent(directory)?.FullName;
        }
    }

    private static void LoadFile(string path)
    {
        foreach (string rawLine in File.ReadLines(path))
        {
            string line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;

            int separator = line.IndexOf('=');
            if (separator <= 0) continue;

            string name = line[..separator].Trim();
            if (string.IsNullOrEmpty(name) || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(name)))
                continue;

            string value = line[(separator + 1)..].Trim();
            if (value.Length >= 2 &&
                ((value[0] == '"' && value[^1] == '"') || (value[0] == '\'' && value[^1] == '\'')))
            {
                value = value[1..^1];
            }

            Environment.SetEnvironmentVariable(name, value);
        }
    }
}
