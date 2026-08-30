using MMO.Core.Enums;
using MMO.Core.Messages;
using MMO.Core.Networking;
using MMO.MasterServer.Registry;

namespace MMO.MasterServer.Handlers;

public sealed class GatewayClientConnectionHandler
{
    private readonly SocketServer server;
    private readonly ServiceRegistry services;
    private readonly ClientRegistry clients;
    private int gatewayConnectionId;

    public event Func<MasterClientConnection, NetworkPacket, Task>? PacketReceived;

    public GatewayClientConnectionHandler(SocketServer server, ServiceRegistry services, ClientRegistry clients)
    {
        this.server = server;
        this.services = services;
        this.clients = clients;
    }

    public void Register()
    {
        server.Disconnected += OnServiceDisconnected;
        server.RegisterHandler<GatewayClientConnectedMessage>(OnClientConnectedAsync);
        server.RegisterHandler<GatewayClientDisconnectedMessage>(OnClientDisconnectedAsync);
        server.RegisterHandler<GatewayClientSyncMessage>(OnClientSyncAsync);
        server.RegisterHandler<GatewayPacket>(OnGatewayPacketAsync);
    }

    public Task<bool> SendAsync(MasterClientConnection client, NetworkPacket packet, CancellationToken cancellationToken = default)
    {
        int ownerConnectionId = Volatile.Read(ref gatewayConnectionId);
        return ownerConnectionId == 0
            ? Task.FromResult(false)
            : server.SendAsync(ownerConnectionId, new GatewayPacket
            {
                ConnectionId = client.GatewayConnectionId,
                Packet = packet
            }, cancellationToken);
    }

    private Task OnClientConnectedAsync(int senderConnectionId, GatewayClientConnectedMessage message)
    {
        if (!IsGateway(senderConnectionId)) return Task.CompletedTask;
        clients.TryAdd(message.ConnectionId);
        Console.WriteLine($"[Master] Gateway client {message.ConnectionId} connected.");
        return Task.CompletedTask;
    }

    private Task OnClientDisconnectedAsync(int senderConnectionId, GatewayClientDisconnectedMessage message)
    {
        if (!IsGateway(senderConnectionId)) return Task.CompletedTask;
        if (clients.Remove(message.ConnectionId) is not null)
            Console.WriteLine($"[Master] Gateway client {message.ConnectionId} disconnected.");
        return Task.CompletedTask;
    }

    private Task OnClientSyncAsync(int senderConnectionId, GatewayClientSyncMessage message)
    {
        if (!IsGateway(senderConnectionId)) return Task.CompletedTask;
        clients.Synchronize(message.ConnectionIds);
        Console.WriteLine($"[Master] Synchronized {message.ConnectionIds.Count} Gateway clients.");
        return Task.CompletedTask;
    }

    private async Task OnGatewayPacketAsync(int senderConnectionId, GatewayPacket message)
    {
        if (!IsGateway(senderConnectionId)) return;
        MasterClientConnection? client = clients.GetByGatewayConnection(message.ConnectionId);
        if (client is null) return;

        if (PacketReceived is not { } callbacks) return;
        foreach (Func<MasterClientConnection, NetworkPacket, Task> callback in callbacks.GetInvocationList())
            await callback(client, message.Packet).ConfigureAwait(false);
    }

    private bool IsGateway(int senderConnectionId)
    {
        ServiceConnection? service = services.GetByConnection(senderConnectionId);
        if (service?.ServiceType != ServiceType.Gateway) return false;

        int current = Volatile.Read(ref gatewayConnectionId);
        return current == senderConnectionId ||
            (current == 0 && Interlocked.CompareExchange(ref gatewayConnectionId, senderConnectionId, 0) == 0);
    }

    private void OnServiceDisconnected(int connectionId)
    {
        if (Interlocked.CompareExchange(ref gatewayConnectionId, 0, connectionId) != connectionId) return;
        clients.Clear();
        Console.WriteLine("[Master] Gateway disconnected; client registry cleared.");
    }
}
