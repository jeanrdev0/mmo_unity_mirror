using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using MMO.Core.Networking;

namespace MMO.Gateway.Security;

public sealed class GatewayRateLimiter
{
    private readonly SocketServer server;
    private readonly GatewayRateLimitOptions options;
    private readonly ConcurrentDictionary<int, ConnectionLimit> connections = [];
    private readonly ConcurrentDictionary<IPAddress, int> connectionsByIp = [];

    public GatewayRateLimiter(SocketServer server, GatewayRateLimitOptions options)
    {
        this.server = server;
        this.options = options;
    }

    public void Register()
    {
        server.Connected += OnConnected;
        server.Disconnected += OnDisconnected;
        server.PacketFilter += AllowPacket;
    }

    private void OnConnected(int connectionId)
    {
        if (!server.TryGetRemoteEndPoint(connectionId, out IPEndPoint? endpoint) || endpoint is null)
        {
            Reject(connectionId, "remote address unavailable");
            return;
        }

        IPAddress address = Normalize(endpoint.Address);
        connections[connectionId] = new ConnectionLimit(address);
        int ipConnections = connectionsByIp.AddOrUpdate(address, 1, static (_, count) => count + 1);

        if (server.ConnectionCount > options.MaxConnections)
            Reject(connectionId, $"server connection limit ({options.MaxConnections}) exceeded");
        else if (ipConnections > options.MaxConnectionsPerIp)
            Reject(connectionId, $"connection limit for {address} ({options.MaxConnectionsPerIp}) exceeded");
    }

    private void OnDisconnected(int connectionId)
    {
        if (!connections.TryRemove(connectionId, out ConnectionLimit? connection))
            return;

        while (connectionsByIp.TryGetValue(connection.Address, out int count))
        {
            if (count <= 1)
            {
                ICollection<KeyValuePair<IPAddress, int>> entries = connectionsByIp;
                if (entries.Remove(new KeyValuePair<IPAddress, int>(connection.Address, count)))
                    break;
            }
            else if (connectionsByIp.TryUpdate(connection.Address, count - 1, count))
            {
                break;
            }
        }
    }

    private bool AllowPacket(int connectionId, int framedSize)
    {
        if (!connections.TryGetValue(connectionId, out ConnectionLimit? connection))
            return false;

        lock (connection.SyncRoot)
        {
            long now = Stopwatch.GetTimestamp();
            if (Stopwatch.GetElapsedTime(connection.WindowStarted, now) >= TimeSpan.FromSeconds(1))
            {
                connection.WindowStarted = now;
                connection.PacketCount = 0;
                connection.ByteCount = 0;
            }

            connection.PacketCount++;
            connection.ByteCount += framedSize;

            if (connection.PacketCount <= options.MaxPacketsPerSecond &&
                connection.ByteCount <= options.MaxBytesPerSecond)
            {
                return true;
            }
        }

        Console.Error.WriteLine(
            $"[Gateway] Rate limit exceeded by connection {connectionId} ({connection.Address}); disconnecting.");
        return false;
    }

    private void Reject(int connectionId, string reason)
    {
        Console.Error.WriteLine($"[Gateway] Rejected connection {connectionId}: {reason}.");
        server.Disconnect(connectionId);
    }

    private static IPAddress Normalize(IPAddress address) =>
        address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;

    private sealed class ConnectionLimit(IPAddress address)
    {
        public object SyncRoot { get; } = new();
        public IPAddress Address { get; } = address;
        public long WindowStarted { get; set; } = Stopwatch.GetTimestamp();
        public int PacketCount { get; set; }
        public long ByteCount { get; set; }
    }
}
