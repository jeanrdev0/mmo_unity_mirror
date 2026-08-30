using MMO.Core.Messages;
using MMO.Core.Networking;
using MMO.Gateway.Registry;

namespace MMO.Gateway.Handlers;

public sealed class ClientConnectionHandler
{
    private readonly SocketServer server;
    private readonly SocketClient masterClient;
    private readonly ClientRegistry registry;
    private readonly MasterConnectionState masterState;

    public ClientConnectionHandler(
        SocketServer server,
        SocketClient masterClient,
        ClientRegistry registry,
        MasterConnectionState masterState)
    {
        this.server = server;
        this.masterClient = masterClient;
        this.registry = registry;
        this.masterState = masterState;
    }

    public void Register()
    {
        server.Connected += OnConnected;
        server.Disconnected += OnDisconnected;
        server.PacketReceived += OnPacketReceivedAsync;
    }

    private void OnConnected(int connectionId)
    {
        if (!masterState.IsRegistered)
        {
            Console.WriteLine($"[Gateway] Rejected client connection {connectionId}: Master unavailable.");
            server.Disconnect(connectionId);
            return;
        }

        if (!server.TryGetRemoteEndPoint(connectionId, out var endpoint) || endpoint is null ||
            !registry.TryAdd(connectionId, endpoint.Address))
        {
            Console.Error.WriteLine($"[Gateway] Could not register client connection {connectionId}.");
            server.Disconnect(connectionId);
            return;
        }

        Console.WriteLine($"[Gateway] Client connection {connectionId} opened.");
        _ = NotifyMasterAsync(new GatewayClientConnectedMessage { ConnectionId = connectionId });
    }

    private void OnDisconnected(int connectionId)
    {
        if (!registry.Remove(connectionId)) return;
        Console.WriteLine($"[Gateway] Client connection {connectionId} closed.");
        _ = NotifyMasterAsync(new GatewayClientDisconnectedMessage { ConnectionId = connectionId });
    }

    private async Task OnPacketReceivedAsync(int connectionId, NetworkPacket packet)
    {
        if (!registry.Contains(connectionId)) return;

        await masterClient.SendAsync(new GatewayPacket
        {
            ConnectionId = connectionId,
            Packet = packet
        }).ConfigureAwait(false);
    }

    private async Task NotifyMasterAsync<T>(T message)
    {
        if (!masterClient.IsConnected) return;

        try
        {
            await masterClient.SendAsync(message).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"[Gateway] Could not notify Master: {exception.Message}");
        }
    }
}
