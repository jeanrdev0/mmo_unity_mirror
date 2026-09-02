using System.Collections.Concurrent;
using System.Diagnostics;
using MMO.Core.Enums;
using MMO.InstanceManager.Registry;

namespace MMO.InstanceManager.Services;

public sealed class InstanceProcessLauncher : IInstanceLauncher
{
    private static readonly TimeSpan RegistrationTimeout = TimeSpan.FromSeconds(60);
    private readonly InstanceRegistry registry;
    private readonly string masterHost;
    private readonly int masterPort;
    private readonly string managerHost;
    private readonly int managerPort;
    private readonly string advertisedHost;
    private readonly int maxPlayers;
    private readonly ConcurrentDictionary<string, Process> processes = new(StringComparer.OrdinalIgnoreCase);
    private int nextPort;

    public InstanceProcessLauncher(
        InstanceRegistry registry,
        string masterHost,
        int masterPort,
        string managerHost,
        int managerPort)
    {
        this.registry = registry;
        this.masterHost = masterHost;
        this.masterPort = masterPort;
        this.managerHost = managerHost;
        this.managerPort = managerPort;
        advertisedHost = Environment.GetEnvironmentVariable("MMO_INSTANCE_ADVERTISED_HOST") ?? "127.0.0.1";
        maxPlayers = GetInt("MMO_INSTANCE_MAX_PLAYERS", 5, 1, 1000);
        nextPort = GetInt("MMO_INSTANCE_PORT_START", 10000, 1, ushort.MaxValue) - 1;
    }

    public async Task<InstanceLaunchOutcome> LaunchAsync(
        InstanceType instanceType,
        CancellationToken cancellationToken)
    {
        if (instanceType == InstanceType.World)
            return InstanceLaunchOutcome.Failed("World is not managed by Instance Manager.");

        string? executable = ResolveExecutable();
        if (executable is null)
        {
            return InstanceLaunchOutcome.Failed(
                "Unity server executable was not found. Build the server or set MMO_INSTANCE_SERVER_EXECUTABLE.");
        }

        int port = Interlocked.Increment(ref nextPort);
        if (port > ushort.MaxValue)
            return InstanceLaunchOutcome.Failed("No instance ports are available.");

        string instanceId = $"{instanceType.ToString().ToLowerInvariant()}-{Guid.NewGuid():N}"[..17];
        string sceneName = GetSceneName(instanceType);
        string executableDirectory = Path.GetDirectoryName(executable)!;
        string logDirectory = Path.Combine(executableDirectory, "InstanceLogs");
        Directory.CreateDirectory(logDirectory);

        ProcessStartInfo startInfo = new(executable)
        {
            WorkingDirectory = executableDirectory,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        AddArgument(startInfo, "-batchmode");
        AddArgument(startInfo, "-nographics");
        AddArgument(startInfo, "-logFile", Path.Combine(logDirectory, $"{instanceId}.log"));
        AddArgument(startInfo, "-mode", "instance");
        AddArgument(startInfo, "-instanceType", instanceType.ToString());
        AddArgument(startInfo, "-scene", sceneName);
        AddArgument(startInfo, "-masterHost", masterHost);
        AddArgument(startInfo, "-masterPort", masterPort.ToString());
        AddArgument(startInfo, "-managerHost", managerHost);
        AddArgument(startInfo, "-managerPort", managerPort.ToString());
        AddArgument(startInfo, "-instanceId", instanceId);
        AddArgument(startInfo, "-advertisedHost", advertisedHost);
        AddArgument(startInfo, "-mirrorPort", port.ToString());
        AddArgument(startInfo, "-maxPlayers", maxPlayers.ToString());

        Process? process;
        try
        {
            process = Process.Start(startInfo);
        }
        catch (Exception exception)
        {
            return InstanceLaunchOutcome.Failed($"Could not start the Unity server: {exception.Message}");
        }

        if (process is null)
            return InstanceLaunchOutcome.Failed("Could not start the Unity server process.");

        processes[instanceId] = process;

        Console.WriteLine($"[InstanceManager] Started {instanceType} instance '{instanceId}' on port {port}.");
        DateTimeOffset deadline = DateTimeOffset.UtcNow.Add(RegistrationTimeout);
        while (DateTimeOffset.UtcNow < deadline)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (process.HasExited)
                return InstanceLaunchOutcome.Failed($"Instance process exited with code {process.ExitCode}.");

            ManagedInstance? instance = registry.GetByInstanceId(instanceId);
            if (instance?.State == InstanceState.Ready)
            {
                TrackProcessExit(instanceId, process);
                return InstanceLaunchOutcome.Succeeded(instanceId);
            }
            await Task.Delay(250, cancellationToken).ConfigureAwait(false);
        }

        StopProcess(instanceId, process);
        return InstanceLaunchOutcome.Failed("Instance did not register before the startup timeout.");
    }

    private static void AddArgument(ProcessStartInfo startInfo, params string[] values)
    {
        foreach (string value in values)
            startInfo.ArgumentList.Add(value);
    }

    private static string GetSceneName(InstanceType instanceType) => instanceType switch
    {
        InstanceType.Dungeon => "Dungeon",
        InstanceType.Arena => "Arena",
        InstanceType.Battleground => "Battleground",
        _ => "World"
    };

    private static int GetInt(string variable, int defaultValue, int minimum, int maximum)
    {
        string? value = Environment.GetEnvironmentVariable(variable);
        return int.TryParse(value, out int parsed) && parsed >= minimum && parsed <= maximum
            ? parsed
            : defaultValue;
    }

    private static string? ResolveExecutable()
    {
        string? configured = Environment.GetEnvironmentVariable("MMO_INSTANCE_SERVER_EXECUTABLE");
        if (!string.IsNullOrWhiteSpace(configured))
        {
            string fullPath = Path.GetFullPath(configured);
            return File.Exists(fullPath) ? fullPath : null;
        }

        string executableName = OperatingSystem.IsWindows()
            ? "MultiplayerProjectServer.exe"
            : "MultiplayerProjectServer.x86_64";
        string platform = OperatingSystem.IsWindows() ? "Windows" : "Linux";

        foreach (string start in new[] { Environment.CurrentDirectory, AppContext.BaseDirectory })
        {
            DirectoryInfo? directory = new(Path.GetFullPath(start));
            for (int level = 0; level < 8 && directory is not null; level++, directory = directory.Parent)
            {
                string direct = Path.Combine(directory.FullName, "Builds", platform, "Server", executableName);
                if (File.Exists(direct)) return direct;

                string repository = Path.Combine(
                    directory.FullName,
                    "MultiplayerProject",
                    "Builds",
                    platform,
                    "Server",
                    executableName);
                if (File.Exists(repository)) return repository;
            }
        }

        return null;
    }

    private void StopProcess(string instanceId, Process process)
    {
        if (!processes.TryRemove(instanceId, out _))
            return;

        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
        }
        finally
        {
            process.Dispose();
        }
    }

    private void TrackProcessExit(string instanceId, Process process)
    {
        process.EnableRaisingEvents = true;
        process.Exited += (_, _) =>
        {
            if (!processes.TryRemove(instanceId, out _))
                return;

            try
            {
                Console.WriteLine($"[InstanceManager] Process for '{instanceId}' exited with code {process.ExitCode}.");
            }
            catch (InvalidOperationException)
            {
                Console.WriteLine($"[InstanceManager] Process for '{instanceId}' exited.");
            }
            finally
            {
                process.Dispose();
            }
        };
    }

    public ValueTask DisposeAsync()
    {
        foreach ((string instanceId, Process process) in processes.ToArray())
            StopProcess(instanceId, process);
        return ValueTask.CompletedTask;
    }
}

public sealed record InstanceLaunchOutcome(bool Success, string? InstanceId, string? Error)
{
    public static InstanceLaunchOutcome Succeeded(string instanceId) => new(true, instanceId, null);
    public static InstanceLaunchOutcome Failed(string error) => new(false, null, error);
}
