using MMO.Core.Enums;
using MMO.Core.Messages;
using MMO.Core.Networking;
using MMO.InstanceManager.Registry;

namespace MMO.InstanceManager.Handlers;

public sealed class MasterConnectionHandler
{
    private readonly SocketClient client;
    private readonly string serviceId;
    private readonly SocketServer instanceServer;
    private readonly InstanceRegistry instances;

    public MasterConnectionHandler(SocketClient client, string serviceId, SocketServer instanceServer, InstanceRegistry instances)
    {
        this.client = client;
        this.serviceId = serviceId;
        this.instanceServer = instanceServer;
        this.instances = instances;
    }

    public void Register()
    {
        client.Connected += OnConnectedAsync;
        client.Disconnected += () => Console.WriteLine("[InstanceManager] Disconnected from Master.");
        client.RegisterHandler<ServiceRegisterResultMessage>(OnRegisterResultAsync);
        client.RegisterHandler<InstanceRegisterResultMessage>(OnInstanceRegisterResultAsync);
    }

    private async Task OnConnectedAsync()
    {
        Console.WriteLine("[InstanceManager] Connected to Master. Registering service...");
        await client.SendAsync(new ServiceRegisterMessage
        {
            ServiceId = serviceId,
            ServiceType = ServiceType.InstanceManager
        }).ConfigureAwait(false);
    }

    private async Task OnRegisterResultAsync(ServiceRegisterResultMessage message)
    {
        if (message.Success)
        {
            Console.WriteLine($"[InstanceManager] Service '{serviceId}' registered successfully.");
            foreach (ManagedInstance instance in instances.GetAll())
                await client.SendAsync(instance.ToRegisterMessage()).ConfigureAwait(false);
        }
        else
        {
            Console.Error.WriteLine($"[InstanceManager] Registration rejected: {message.Error}");
            client.Disconnect();
        }

    }

    private Task OnInstanceRegisterResultAsync(InstanceRegisterResultMessage message)
    {
        if (message.Success)
            Console.WriteLine($"[InstanceManager] Instance '{message.InstanceId}' synchronized with Master.");
        else
        {
            Console.Error.WriteLine($"[InstanceManager] Master rejected instance '{message.InstanceId}': {message.Error}");
            ManagedInstance? instance = instances.RemoveByInstanceId(message.InstanceId);
            if (instance is not null)
                instanceServer.Disconnect(instance.ConnectionId);
        }

        return Task.CompletedTask;
    }
}
