using MMO.Core.Enums;
using MMO.Core.Messages;
using MMO.Core.Networking;

namespace MMO.Gateway.Handlers;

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
        client.Disconnected += () => Console.WriteLine("[Gateway] Disconnected from Master.");
        client.RegisterHandler<ServiceRegisterResultMessage>(OnRegisterResultAsync);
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

    private Task OnRegisterResultAsync(ServiceRegisterResultMessage message)
    {
        if (message.Success)
            Console.WriteLine($"[Gateway] Service '{serviceId}' registered successfully.");
        else
        {
            Console.Error.WriteLine($"[Gateway] Registration rejected: {message.Error}");
            client.Disconnect();
        }

        return Task.CompletedTask;
    }
}
