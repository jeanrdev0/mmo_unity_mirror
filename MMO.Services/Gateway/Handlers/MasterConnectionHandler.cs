using MMO.Core.Enums;
using MMO.Core.Messages;
using MMO.Core.Networking;
using MMO.Gateway.Registry;

namespace MMO.Gateway.Handlers;

public sealed class MasterConnectionHandler
{
    private readonly SocketClient client;
    private readonly string serviceId;
    private readonly SocketServer server;
    private readonly ClientRegistry registry;

    public MasterConnectionHandler(SocketClient client, string serviceId, SocketServer server, ClientRegistry registry)
    {
        this.client = client;
        this.serviceId = serviceId;
        this.server = server;
        this.registry = registry;
    }

    public void Register()
    {
        client.Connected += OnConnectedAsync;
        client.Disconnected += () => Console.WriteLine("[Gateway] Disconnected from Master.");
        client.RegisterHandler<ServiceRegisterResultMessage>(OnRegisterResultAsync);
        client.RegisterHandler<GatewayPacket>(OnGatewayPacketAsync);
    }

    private async Task OnConnectedAsync()
    {
        Console.WriteLine("[Gateway] Connected to Master. Registering service...");
        await client.SendAsync(new ServiceRegisterMessage
        {
            ServiceId = serviceId,
            ServiceType = ServiceType.Gateway
        }).ConfigureAwait(false);
    }

    private async Task OnRegisterResultAsync(ServiceRegisterResultMessage message)
    {
        if (message.Success)
        {
            Console.WriteLine($"[Gateway] Service '{serviceId}' registered successfully.");
            await client.SendAsync(new GatewayClientSyncMessage
            {
                ConnectionIds = [.. registry.GetConnectionIds()]
            }).ConfigureAwait(false);
        }
        else
        {
            Console.Error.WriteLine($"[Gateway] Registration rejected: {message.Error}");
            client.Disconnect();
        }

    }

    private async Task OnGatewayPacketAsync(GatewayPacket message)
    {
        if (!registry.Contains(message.ConnectionId)) return;
        await server.SendPacketAsync(message.ConnectionId, message.Packet).ConfigureAwait(false);
    }
}
