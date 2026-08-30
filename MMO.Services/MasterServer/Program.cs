using MMO.Core.Networking;
using MMO.MasterServer.Handlers;
using MMO.MasterServer.Registry;
using MMO.MasterServer.Utils;

int port = GetPort("MMO_MASTER_PORT", 7000);
using CancellationTokenSource shutdown = new();

Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    shutdown.Cancel();
};

await using SocketServer server = new(port);
ServiceRegistry registry = new();
new ServiceConnectionHandler(server, registry).Register();
InstanceRegistry instanceRegistry = new();
new InstanceConnectionHandler(server, registry, instanceRegistry).Register();
ClientRegistry clientRegistry = new();
GatewayClientConnectionHandler gatewayClients = new(server, registry, clientRegistry);
gatewayClients.Register();
new LoginHandler(gatewayClients, clientRegistry, new DataBase()).Register();

Console.WriteLine($"[Master] Starting on port {port}.");
await server.StartAsync(shutdown.Token);

static int GetPort(string variable, int defaultPort)
{
    string? value = Environment.GetEnvironmentVariable(variable);
    return int.TryParse(value, out int port) && port is > 0 and <= ushort.MaxValue ? port : defaultPort;
}
