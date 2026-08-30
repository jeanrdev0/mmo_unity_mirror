using MMO.Core.Networking;

namespace MMO.Gateway.Handlers;

public sealed class ClientConnectionHandler
{
    private readonly SocketServer server;

    public ClientConnectionHandler(SocketServer server) => this.server = server;

    public void Register()
    {
        server.Connected += id => Console.WriteLine($"[Gateway] Client connection {id} opened.");
        server.Disconnected += id => Console.WriteLine($"[Gateway] Client connection {id} closed.");
    }
}
