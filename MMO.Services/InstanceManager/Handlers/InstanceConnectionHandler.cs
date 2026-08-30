using MMO.Core.Networking;

namespace MMO.InstanceManager.Handlers;

public sealed class InstanceConnectionHandler
{
    private readonly SocketServer server;

    public InstanceConnectionHandler(SocketServer server) => this.server = server;

    public void Register()
    {
        server.Connected += id => Console.WriteLine($"[InstanceManager] Instance connection {id} opened.");
        server.Disconnected += id => Console.WriteLine($"[InstanceManager] Instance connection {id} closed.");
    }
}
