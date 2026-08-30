using MMO.Core.Messages;
using MMO.Core.Networking;
using MMO.InstanceManager.Registry;

namespace MMO.InstanceManager.Handlers;

public sealed class InstanceConnectionHandler
{
    private readonly SocketServer server;
    private readonly SocketClient masterClient;
    private readonly InstanceRegistry registry;

    public InstanceConnectionHandler(SocketServer server, SocketClient masterClient, InstanceRegistry registry)
    {
        this.server = server;
        this.masterClient = masterClient;
        this.registry = registry;
    }

    public void Register()
    {
        server.Connected += id => Console.WriteLine($"[InstanceManager] Instance connection {id} opened.");
        server.Disconnected += OnDisconnected;
        server.RegisterHandler<InstanceRegisterMessage>(OnRegisterAsync);
        server.RegisterHandler<InstanceHeartbeatMessage>(OnHeartbeatAsync);
    }

    private async Task OnRegisterAsync(int connectionId, InstanceRegisterMessage message)
    {
        bool registered = registry.TryRegister(connectionId, message, out ManagedInstance? instance);
        await server.SendAsync(connectionId, new InstanceRegisterResultMessage
        {
            InstanceId = message.InstanceId,
            Success = registered,
            Error = registered ? null : "World is not managed here, data is invalid, or InstanceId already exists."
        }).ConfigureAwait(false);

        if (!registered)
        {
            Console.Error.WriteLine($"[InstanceManager] Rejected instance '{message.InstanceId}' ({message.InstanceType}).");
            server.Disconnect(connectionId);
            return;
        }

        Console.WriteLine($"[InstanceManager] Registered {instance!.InstanceType} instance '{instance.InstanceId}'.");
        if (!await masterClient.SendAsync(instance.ToRegisterMessage()).ConfigureAwait(false))
            Console.WriteLine($"[InstanceManager] Master offline; '{instance.InstanceId}' will sync after reconnect.");
    }

    private async Task OnHeartbeatAsync(int connectionId, InstanceHeartbeatMessage message)
    {
        if (!registry.UpdateHeartbeat(connectionId, message))
        {
            Console.Error.WriteLine($"[InstanceManager] Invalid heartbeat for connection {connectionId}; disconnecting.");
            server.Disconnect(connectionId);
            return;
        }

        await masterClient.SendAsync(message).ConfigureAwait(false);
    }

    private void OnDisconnected(int connectionId)
    {
        ManagedInstance? instance = registry.RemoveByConnection(connectionId);
        if (instance is null)
        {
            Console.WriteLine($"[InstanceManager] Unregistered instance connection {connectionId} closed.");
            return;
        }

        Console.WriteLine($"[InstanceManager] Instance '{instance.InstanceId}' disconnected.");
        _ = masterClient.SendAsync(new InstanceUnregisterMessage { InstanceId = instance.InstanceId });
    }
}
