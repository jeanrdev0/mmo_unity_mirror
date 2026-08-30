using MMO.Core.Messages;
using MMO.Core.Networking;
using MMO.MasterServer.Registry;

namespace MMO.MasterServer.Handlers;

public sealed class ServiceConnectionHandler
{
    private readonly SocketServer server;
    private readonly ServiceRegistry registry;

    public ServiceConnectionHandler(SocketServer server, ServiceRegistry registry)
    {
        this.server = server;
        this.registry = registry;
    }

    public void Register()
    {
        server.Connected += id => Console.WriteLine($"[Master] Connection {id} opened.");
        server.Disconnected += OnDisconnected;
        server.RegisterHandler<ServiceRegisterMessage>(OnServiceRegisterAsync);
    }

    private void OnDisconnected(int connectionId)
    {
        ServiceConnection? service = registry.Remove(connectionId);
        Console.WriteLine(service is null
            ? $"[Master] Unregistered connection {connectionId} closed."
            : $"[Master] Service '{service.ServiceId}' disconnected.");
    }

    private async Task OnServiceRegisterAsync(int connectionId, ServiceRegisterMessage message)
    {
        bool registered = registry.TryRegister(connectionId, message.ServiceId, message.ServiceType, out ServiceConnection? service);
        await server.SendAsync(connectionId, new ServiceRegisterResultMessage
        {
            Success = registered,
            Error = registered ? null : "ServiceId is empty or already registered."
        }).ConfigureAwait(false);

        if (!registered)
        {
            Console.Error.WriteLine($"[Master] Rejected duplicate/invalid ServiceId '{message.ServiceId}'.");
            server.Disconnect(connectionId);
            return;
        }

        Console.WriteLine($"[Master] Registered {service!.ServiceType} service '{service.ServiceId}'.");
    }
}
