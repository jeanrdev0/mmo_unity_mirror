using Microsoft.EntityFrameworkCore;
using MMO.Core.Networking;
using MMO.MasterServer.Data;
using MMO.MasterServer.Handlers;
using MMO.MasterServer.Registry;

DatabaseConfiguration.LoadLocalEnvironment();
string connectionString = DatabaseConfiguration.GetConnectionString();
DbContextOptions<MmoDbContext> databaseOptions = new DbContextOptionsBuilder<MmoDbContext>()
    .UseNpgsql(connectionString)
    .Options;

int port = GetPort("MMO_MASTER_PORT", 7000);
using CancellationTokenSource shutdown = new();

Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    shutdown.Cancel();
};

await DatabaseInitializer.InitializeAsync(databaseOptions, shutdown.Token);
Console.WriteLine("[Master/Database] PostgreSQL connected and migrations applied.");

await using SocketServer server = new(port);
ServiceRegistry registry = new();
new ServiceConnectionHandler(server, registry).Register();
InstanceRegistry instanceRegistry = new();
new InstanceConnectionHandler(server, registry, instanceRegistry).Register();
ClientRegistry clientRegistry = new();
GatewayClientConnectionHandler gatewayClients = new(server, registry, clientRegistry);
gatewayClients.Register();
AccountRepository accounts = new(databaseOptions);
GameTicketRegistry gameTickets = new();
InstanceAllocationService instanceAllocation = new(server, registry, instanceRegistry);
instanceAllocation.Register();
new LoginHandler(gatewayClients, clientRegistry, accounts).Register();
new CharacterHandler(gatewayClients, clientRegistry, accounts, instanceRegistry, gameTickets).Register();
new GameTicketHandler(server, instanceRegistry, clientRegistry, gameTickets).Register();
new InstanceTravelHandler(server, instanceRegistry, clientRegistry, gameTickets, instanceAllocation).Register();

Console.WriteLine($"[Master] Starting on port {port}.");
await server.StartAsync(shutdown.Token);

static int GetPort(string variable, int defaultPort)
{
    string? value = Environment.GetEnvironmentVariable(variable);
    return int.TryParse(value, out int port) && port is > 0 and <= ushort.MaxValue ? port : defaultPort;
}
