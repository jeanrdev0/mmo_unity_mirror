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
    private readonly MasterConnectionState state;

    public MasterConnectionHandler(
        SocketClient client,
        string serviceId,
        SocketServer server,
        ClientRegistry registry,
        MasterConnectionState state)
    {
        this.client = client;
        this.serviceId = serviceId;
        this.server = server;
        this.registry = registry;
        this.state = state;
    }

    public void Register()
    {
        client.Connected += OnConnectedAsync;
        client.Disconnected += OnDisconnected;
        client.RegisterHandler<ServiceRegisterResultMessage>(OnRegisterResultAsync);
        client.RegisterHandler<GatewayPacket>(OnGatewayPacketAsync);
    }

    private async Task OnConnectedAsync()
    {
        state.MarkDisconnected();
        Console.WriteLine("[Gateway] Connected to Master. Registering service...");
        await client.SendAsync(new ServiceRegisterMessage
        {
            ServiceId = serviceId,
            ServiceType = ServiceType.Gateway
        }).ConfigureAwait(false);
    }

    private Task OnRegisterResultAsync(ServiceRegisterResultMessage message)
    {
        if (message.Success)
        {
            state.MarkRegistered();
            Console.WriteLine($"[Gateway] Service '{serviceId}' registered successfully.");
        }
        else
        {
            Console.Error.WriteLine($"[Gateway] Registration rejected: {message.Error}");
            client.Disconnect();
        }

        return Task.CompletedTask;
    }

    private void OnDisconnected()
    {
        state.MarkDisconnected();
        Console.WriteLine("[Gateway] Disconnected from Master; disconnecting all clients.");
        _ = DisconnectClientsAsync();
    }

    private async Task DisconnectClientsAsync()
    {
        foreach (int connectionId in server.GetConnectionIds())
        {
            await server.SendAsync(connectionId, new GatewayStatusMessage
            {
                Ready = false,
                Message = "Server connection was lost. Please restart the game and try again."
            }).ConfigureAwait(false);
            server.Disconnect(connectionId);
        }
    }

    private async Task OnGatewayPacketAsync(GatewayPacket message)
    {
        if (!registry.Contains(message.ConnectionId)) return;
        await server.SendPacketAsync(message.ConnectionId, message.Packet).ConfigureAwait(false);
    }
}
