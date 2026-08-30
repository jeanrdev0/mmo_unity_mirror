using System.Collections.Concurrent;
using System.Net;

namespace MMO.Gateway.Registry;

public sealed class ClientRegistry
{
    private readonly ConcurrentDictionary<int, GatewayClientConnection> clients = [];

    public bool TryAdd(int connectionId, IPAddress remoteAddress) =>
        clients.TryAdd(connectionId, new GatewayClientConnection(connectionId, remoteAddress, DateTimeOffset.UtcNow));

    public bool Remove(int connectionId) => clients.TryRemove(connectionId, out _);
    public bool Contains(int connectionId) => clients.ContainsKey(connectionId);
    public IReadOnlyCollection<int> GetConnectionIds() => [.. clients.Keys];
}
