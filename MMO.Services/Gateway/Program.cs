using MMO.Core.Networking;
using MMO.Gateway.Handlers;
using MMO.Gateway.Registry;
using MMO.Gateway.Security;

string masterHost = Environment.GetEnvironmentVariable("MMO_MASTER_HOST") ?? "127.0.0.1";
int masterPort = GetPort("MMO_MASTER_PORT", 7000);
int gatewayPort = GetPort("MMO_GATEWAY_PORT", 8000);
string serviceId = Environment.GetEnvironmentVariable("MMO_GATEWAY_SERVICE_ID") ?? "gateway";
GatewayRateLimitOptions rateLimits = new()
{
    MaxConnections = GetPositiveInt("MMO_GATEWAY_MAX_CONNECTIONS", 10_000),
    MaxConnectionsPerIp = GetPositiveInt("MMO_GATEWAY_MAX_CONNECTIONS_PER_IP", 10),
    MaxPacketsPerSecond = GetPositiveInt("MMO_GATEWAY_PACKETS_PER_SECOND", 10),
    MaxBytesPerSecond = GetPositiveInt("MMO_GATEWAY_BYTES_PER_SECOND", 256 * 1024)
};
using CancellationTokenSource shutdown = new();

Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    shutdown.Cancel();
};

await using SocketServer server = new(gatewayPort);
await using SocketClient masterClient = new();
ClientRegistry clientRegistry = new();
MasterConnectionState masterState = new();

new GatewayRateLimiter(server, rateLimits).Register();
new ClientConnectionHandler(server, masterClient, clientRegistry, masterState).Register();
new MasterConnectionHandler(masterClient, serviceId, server, clientRegistry, masterState).Register();

Console.WriteLine($"[Gateway] Starting client server on port {gatewayPort}.");
Console.WriteLine(
    $"[Gateway] Limits: {rateLimits.MaxConnections} connections, " +
    $"{rateLimits.MaxConnectionsPerIp}/IP, {rateLimits.MaxPacketsPerSecond} packets/s, " +
    $"{rateLimits.MaxBytesPerSecond} bytes/s per connection.");
Task serverTask = server.StartAsync(shutdown.Token);

Console.WriteLine($"[Gateway] Connecting to Master at {masterHost}:{masterPort}.");
await masterClient.ConnectAsync(masterHost, masterPort, reconnect: true, shutdown.Token);
await serverTask;

static int GetPort(string variable, int defaultPort)
{
    string? value = Environment.GetEnvironmentVariable(variable);
    return int.TryParse(value, out int port) && port is > 0 and <= ushort.MaxValue ? port : defaultPort;
}

static int GetPositiveInt(string variable, int defaultValue)
{
    string? value = Environment.GetEnvironmentVariable(variable);
    return int.TryParse(value, out int parsed) && parsed > 0 ? parsed : defaultValue;
}
