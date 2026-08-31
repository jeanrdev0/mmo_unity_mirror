using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;

namespace MMO.Core.Networking;

public sealed class SocketServer : IAsyncDisposable
{
    private readonly TcpListener listener;
    private readonly ConcurrentDictionary<int, NetworkConnection> connections = [];
    private readonly ConcurrentDictionary<int, Task> receiveTasks = [];
    private readonly ConcurrentDictionary<string, Func<int, NetworkPacket, Task>> handlers = [];
    private readonly SemaphoreSlim lifecycleLock = new(1, 1);

    private CancellationTokenSource? serverCancellation;
    private Task? runTask;
    private int nextConnectionId;
    private int disposed;

    public event Action<int>? Connected;
    public event Action<int>? Disconnected;
    public event Func<int, int, bool>? PacketFilter;
    public event Func<int, NetworkPacket, Task>? PacketReceived;

    public int ConnectionCount => connections.Count;
    public bool IsRunning => runTask is { IsCompleted: false };

    public SocketServer(int port, IPAddress? address = null)
    {
        listener = new TcpListener(address ?? IPAddress.Any, port);
    }

    public void RegisterHandler<T>(Func<int, T, Task> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        string type = typeof(T).Name;

        if (!handlers.TryAdd(type, async (connectionId, packet) =>
            await handler(connectionId, PacketSerializer.DeserializeMessage<T>(packet)).ConfigureAwait(false)))
        {
            throw new InvalidOperationException($"A handler for '{type}' is already registered.");
        }
    }

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed) != 0, this);

        await lifecycleLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (runTask is { IsCompleted: false })
                throw new InvalidOperationException("The socket server is already running.");

            serverCancellation?.Dispose();
            serverCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            listener.Start();
            Console.WriteLine($"SocketServer started on {((IPEndPoint)listener.LocalEndpoint).Port}.");
            runTask = RunAsync(serverCancellation.Token);
        }
        finally
        {
            lifecycleLock.Release();
        }

        await runTask.ConfigureAwait(false);
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                TcpClient client = await listener.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false);
                int connectionId = Interlocked.Increment(ref nextConnectionId);

                try
                {
                    NetworkConnection connection = new(connectionId, client);
                    if (!connections.TryAdd(connectionId, connection))
                        throw new InvalidOperationException($"Connection id {connectionId} is already in use.");

                    InvokeSafely(Connected, connectionId, "Connected");
                    Task receiveTask = ReceiveLoopAsync(connection, cancellationToken);
                    receiveTasks[connectionId] = receiveTask;
                    _ = ObserveReceiveTaskAsync(connectionId, receiveTask);
                }
                catch
                {
                    client.Dispose();
                    throw;
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (ObjectDisposedException) when (cancellationToken.IsCancellationRequested)
        {
        }
        finally
        {
            listener.Stop();
            await CloseAllConnectionsAsync().ConfigureAwait(false);
        }
    }

    public bool IsConnected(int connectionId) => connections.ContainsKey(connectionId);
    public IReadOnlyCollection<int> GetConnectionIds() => [.. connections.Keys];

    public bool TryGetRemoteEndPoint(int connectionId, out IPEndPoint? remoteEndPoint)
    {
        if (connections.TryGetValue(connectionId, out NetworkConnection? connection))
        {
            remoteEndPoint = connection.RemoteEndPoint;
            return remoteEndPoint is not null;
        }

        remoteEndPoint = null;
        return false;
    }

    public Task<bool> SendAsync<T>(int connectionId, T message, CancellationToken cancellationToken = default) =>
        SendCoreAsync(connectionId, connection => connection.SendAsync(message, cancellationToken));

    public Task<bool> SendAsync<T>(int connectionId, T message, string? requestId, CancellationToken cancellationToken = default) =>
        SendCoreAsync(connectionId, connection => connection.SendAsync(message, requestId, cancellationToken));

    public Task<bool> SendPacketAsync(int connectionId, NetworkPacket packet, CancellationToken cancellationToken = default) =>
        SendCoreAsync(connectionId, connection => connection.SendPacketAsync(packet, cancellationToken));

    private async Task<bool> SendCoreAsync(int connectionId, Func<NetworkConnection, Task> send)
    {
        if (!connections.TryGetValue(connectionId, out NetworkConnection? connection))
            return false;

        try
        {
            await send(connection).ConfigureAwait(false);
            return true;
        }
        catch (Exception exception) when (exception is IOException or SocketException or ObjectDisposedException)
        {
            Console.Error.WriteLine($"[SocketServer] Send to connection {connectionId} failed: {exception.Message}");
            Disconnect(connectionId);
            return false;
        }
    }

    public bool Disconnect(int connectionId)
    {
        if (!connections.TryRemove(connectionId, out NetworkConnection? connection))
            return false;

        connection.Close();
        InvokeSafely(Disconnected, connectionId, "Disconnected");
        return true;
    }

    private async Task ReceiveLoopAsync(NetworkConnection connection, CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                byte[]? data = await connection.ReceiveAsync(cancellationToken).ConfigureAwait(false);
                if (data is null)
                    break;

                if (!InvokePacketFilters(connection.ConnectionId, data.Length + sizeof(int)))
                {
                    Disconnect(connection.ConnectionId);
                    break;
                }

                NetworkPacket packet = PacketSerializer.Deserialize(data);
                if (handlers.TryGetValue(packet.Type, out Func<int, NetworkPacket, Task>? handler))
                {
                    await handler(connection.ConnectionId, packet).ConfigureAwait(false);
                    continue;
                }

                await InvokePacketReceivedAsync(connection.ConnectionId, packet).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (exception is IOException or SocketException or ObjectDisposedException)
        {
            if (!cancellationToken.IsCancellationRequested && connections.ContainsKey(connection.ConnectionId))
                Console.Error.WriteLine($"[SocketServer] Connection {connection.ConnectionId} closed: {exception.Message}");
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"[SocketServer] Connection {connection.ConnectionId} failed: {exception}");
        }
        finally
        {
            Disconnect(connection.ConnectionId);
        }
    }

    private async Task InvokePacketReceivedAsync(int connectionId, NetworkPacket packet)
    {
        if (PacketReceived is not { } callbacks)
            return;

        foreach (Func<int, NetworkPacket, Task> callback in callbacks.GetInvocationList())
        {
            try
            {
                await callback(connectionId, packet).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine($"[SocketServer] PacketReceived subscriber failed for connection {connectionId}: {exception}");
            }
        }
    }

    private bool InvokePacketFilters(int connectionId, int framedSize)
    {
        if (PacketFilter is not { } filters)
            return true;

        foreach (Func<int, int, bool> filter in filters.GetInvocationList())
        {
            try
            {
                if (!filter(connectionId, framedSize))
                    return false;
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine($"[SocketServer] PacketFilter failed for connection {connectionId}: {exception}");
                return false;
            }
        }

        return true;
    }

    private static void InvokeSafely(Action<int>? callbacks, int connectionId, string eventName)
    {
        if (callbacks is null)
            return;

        foreach (Action<int> callback in callbacks.GetInvocationList())
        {
            try { callback(connectionId); }
            catch (Exception exception)
            {
                Console.Error.WriteLine($"[SocketServer] {eventName} subscriber failed for connection {connectionId}: {exception}");
            }
        }
    }

    private async Task ObserveReceiveTaskAsync(int connectionId, Task task)
    {
        try { await task.ConfigureAwait(false); }
        finally { receiveTasks.TryRemove(connectionId, out _); }
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        await lifecycleLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        Task? task;
        try
        {
            serverCancellation?.Cancel();
            listener.Stop();
            task = runTask;
        }
        finally
        {
            lifecycleLock.Release();
        }

        if (task is not null)
            await task.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task CloseAllConnectionsAsync()
    {
        foreach (int connectionId in connections.Keys)
            Disconnect(connectionId);

        Task[] pending = [.. receiveTasks.Values];
        if (pending.Length > 0)
            await Task.WhenAll(pending).ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0)
            return;

        await StopAsync().ConfigureAwait(false);
        serverCancellation?.Dispose();
        lifecycleLock.Dispose();
    }
}
