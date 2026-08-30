using MMO.Core.Networking;
using MMO.InstanceManager.Handlers;
using MMO.InstanceManager.Registry;

string masterHost = Environment.GetEnvironmentVariable("MMO_MASTER_HOST") ?? "127.0.0.1";
int masterPort = GetPort("MMO_MASTER_PORT", 7000);
int instancePort = GetPort("MMO_INSTANCE_MANAGER_PORT", 9000);
string serviceId = Environment.GetEnvironmentVariable("MMO_INSTANCE_MANAGER_SERVICE_ID") ?? "instance-manager";
using CancellationTokenSource shutdown = new();

Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    shutdown.Cancel();
};

await using SocketServer server = new(instancePort);
await using SocketClient masterClient = new();
InstanceRegistry registry = new();

new InstanceConnectionHandler(server, masterClient, registry).Register();
new MasterConnectionHandler(masterClient, serviceId, server, registry).Register();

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
