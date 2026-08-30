using MMO.Core.Enums;
using MMO.Core.Messages;
using MMO.Core.Networking;

namespace MMO.InstanceManager.Handlers;

public sealed class MasterConnectionHandler
{
    private readonly SocketClient client;
    private readonly string serviceId;

    public MasterConnectionHandler(SocketClient client, string serviceId)
    {
        this.client = client;
        this.serviceId = serviceId;
    }

    public void Register()
    {
        client.Connected += OnConnectedAsync;
        client.Disconnected += () => Console.WriteLine("[InstanceManager] Disconnected from Master.");
        client.RegisterHandler<ServiceRegisterResultMessage>(OnRegisterResultAsync);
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

    private Task OnRegisterResultAsync(ServiceRegisterResultMessage message)
    {
        if (message.Success)
        {
            Console.WriteLine($"[InstanceManager] Service '{serviceId}' registered successfully.");
        }
        else
        {
            Console.Error.WriteLine($"[InstanceManager] Registration rejected: {message.Error}");
            client.Disconnect();
        }

        return Task.CompletedTask;
    }

}
