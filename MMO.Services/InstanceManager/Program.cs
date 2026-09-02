using MMO.Core.Configuration;
using MMO.Core.Networking;
using MMO.InstanceManager.Handlers;
using MMO.InstanceManager.Registry;
using MMO.InstanceManager.Services;

LocalEnvironment.LoadFromNearestFile();
string masterHost = Environment.GetEnvironmentVariable("MMO_MASTER_HOST") ?? "127.0.0.1";
int masterPort = GetPort("MMO_MASTER_PORT", 7000);
int instancePort = GetPort("MMO_INSTANCE_MANAGER_PORT", 9000);
string serviceId = Environment.GetEnvironmentVariable("MMO_INSTANCE_MANAGER_SERVICE_ID") ?? "instance-manager";
string managerHostForInstances = Environment.GetEnvironmentVariable("MMO_INSTANCE_MANAGER_ADVERTISED_HOST") ?? "127.0.0.1";
using CancellationTokenSource shutdown = new();
using ShutdownRegistration shutdownRegistration = new(shutdown);

await using SocketServer server = new(instancePort);
await using SocketClient masterClient = new();
InstanceRegistry registry = new();
string launchMode = Environment.GetEnvironmentVariable("MMO_INSTANCE_LAUNCH_MODE") ?? "process";
await using IInstanceLauncher launcher = string.Equals(launchMode, "docker", StringComparison.OrdinalIgnoreCase)
    ? await DockerInstanceLauncher.CreateAsync(
        registry,
        masterHost,
        masterPort,
        managerHostForInstances,
        instancePort,
        shutdown.Token)
    : new InstanceProcessLauncher(
        registry,
        masterHost,
        masterPort,
        managerHostForInstances,
        instancePort);

Console.WriteLine($"[InstanceManager] Instance launch mode: {launchMode}.");

new InstanceConnectionHandler(server, registry).Register();
new MasterConnectionHandler(masterClient, serviceId).Register();
new InstanceLaunchHandler(masterClient, registry, launcher, shutdown.Token).Register();

Console.WriteLine($"[InstanceManager] Starting instance server on port {instancePort}.");
Task serverTask = server.StartAsync(shutdown.Token);

Console.WriteLine($"[InstanceManager] Connecting to Master at {masterHost}:{masterPort}.");
await masterClient.ConnectAsync(masterHost, masterPort, reconnect: true, shutdown.Token);
await serverTask;

static int GetPort(string variable, int defaultPort)
{
    string? value = Environment.GetEnvironmentVariable(variable);
    return int.TryParse(value, out int port) && port is > 0 and <= ushort.MaxValue ? port : defaultPort;
}
