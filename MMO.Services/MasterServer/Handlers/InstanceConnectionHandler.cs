using MMO.Core.Enums;
using MMO.Core.Messages;
using MMO.Core.Networking;
using MMO.MasterServer.Registry;

namespace MMO.MasterServer.Handlers;

public sealed class InstanceConnectionHandler
{
    private readonly SocketServer server;
    private readonly ServiceRegistry services;
    private readonly InstanceRegistry instances;

    public InstanceConnectionHandler(SocketServer server, ServiceRegistry services, InstanceRegistry instances)
    {
        this.server = server;
        this.services = services;
        this.instances = instances;
    }

    public void Register()
    {
        server.Disconnected += OnDisconnected;
        server.RegisterHandler<InstanceRegisterMessage>(OnRegisterAsync);
        server.RegisterHandler<InstanceHeartbeatMessage>(OnHeartbeatAsync);
        server.RegisterHandler<InstanceUnregisterMessage>(OnUnregisterAsync);
    }

    private async Task OnRegisterAsync(int connectionId, InstanceRegisterMessage message)
    {
        ServiceConnection? service = services.GetByConnection(connectionId);
        bool allowedSource = message.InstanceType == InstanceType.World
            ? service is null
            : service?.ServiceType == ServiceType.InstanceManager;
        InstanceConnection? instance = null;
        bool registered = allowedSource && instances.TryRegister(connectionId, message, out instance);

        await server.SendAsync(connectionId, new InstanceRegisterResultMessage
        {
            InstanceId = message.InstanceId,
            Success = registered,
            Error = registered ? null : "Invalid source, data, or duplicate InstanceId."
        }).ConfigureAwait(false);

        if (registered)
            Console.WriteLine($"[Master] Registered {instance!.InstanceType} instance '{instance.InstanceId}'.");
        else
            Console.Error.WriteLine($"[Master] Rejected instance '{message.InstanceId}' ({message.InstanceType}).");
    }

    private Task OnHeartbeatAsync(int connectionId, InstanceHeartbeatMessage message)
    {
        if (!instances.UpdateHeartbeat(connectionId, message))
            Console.Error.WriteLine($"[Master] Ignored heartbeat for unknown instance '{message.InstanceId}'.");
        return Task.CompletedTask;
    }

    private Task OnUnregisterAsync(int connectionId, InstanceUnregisterMessage message)
    {
        if (instances.Remove(connectionId, message.InstanceId, out InstanceConnection? instance))
            Console.WriteLine($"[Master] Unregistered instance '{instance!.InstanceId}'.");
        return Task.CompletedTask;
    }

    private void OnDisconnected(int connectionId)
    {
        foreach (InstanceConnection instance in instances.RemoveByOwner(connectionId))
            Console.WriteLine($"[Master] Instance '{instance.InstanceId}' removed with its owner connection.");
    }
}
