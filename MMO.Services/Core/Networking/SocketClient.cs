using System.Collections.Concurrent;
using System.Net.Sockets;

namespace MMO.Core.Networking;

public sealed class SocketClient : IAsyncDisposable
{
    private readonly ConcurrentDictionary<string, Func<NetworkPacket, Task>> handlers = [];
    private readonly SemaphoreSlim connectLock = new(1, 1);
    private readonly object stateLock = new();

    private NetworkConnection? connection;
    private CancellationTokenSource? lifetimeCancellation;
    private Task? reconnectTask;
    private string host = string.Empty;
    private int port;
    private bool reconnectEnabled;
    private int connected;
    private int disposed;

    public event Func<Task>? Connected;
    public event Action? Disconnected;
    public event Func<NetworkPacket, Task>? PacketReceived;

    public bool IsConnected => Volatile.Read(ref connected) != 0;
    public TimeSpan ReconnectDelay { get; set; } = TimeSpan.FromSeconds(3);

    public void RegisterHandler<T>(Func<T, Task> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        string type = typeof(T).Name;

        if (!handlers.TryAdd(type, async packet =>
            await handler(PacketSerializer.DeserializeMessage<T>(packet)).ConfigureAwait(false)))
        {
            throw new InvalidOperationException($"A handler for '{type}' is already registered.");
        }
    }

    public async Task ConnectAsync(
        string host,
        int port,
        bool reconnect = true,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed) != 0, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(host);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(port);
        if (port > ushort.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(port));

        CancellationTokenSource lifetime;
        lock (stateLock)
        {
            this.host = host;
            this.port = port;
            reconnectEnabled = reconnect;

            lifetimeCancellation?.Cancel();
            lifetimeCancellation?.Dispose();
            lifetimeCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            lifetime = lifetimeCancellation;
        }

        CloseCurrentConnection(notify: false);
        await ConnectLoopAsync(lifetime.Token, retry: reconnect).ConfigureAwait(false);
    }

    public Task<bool> SendAsync<T>(T message, CancellationToken cancellationToken = default) =>
        SendCoreAsync(current => current.SendAsync(message, cancellationToken));

    public Task<bool> SendAsync<T>(T message, string? requestId, CancellationToken cancellationToken = default) =>
        SendCoreAsync(current => current.SendAsync(message, requestId, cancellationToken));

    public Task<bool> SendPacketAsync(NetworkPacket packet, CancellationToken cancellationToken = default) =>
        SendCoreAsync(current => current.SendPacketAsync(packet, cancellationToken));

    private async Task<bool> SendCoreAsync(Func<NetworkConnection, Task> send)
    {
        NetworkConnection? current = Volatile.Read(ref connection);
        if (current is null || current.IsClosed || !IsConnected)
            return false;

        try
        {
            await send(current).ConfigureAwait(false);
            return true;
        }
        catch (Exception exception) when (exception is IOException or SocketException or ObjectDisposedException)
        {
            Console.Error.WriteLine($"[SocketClient] Send failed: {exception.Message}");
            HandleConnectionLost(current);
            return false;
        }
    }

    private async Task ConnectLoopAsync(CancellationToken cancellationToken, bool retry)
    {
        await connectLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (IsConnected)
                return;

            while (!cancellationToken.IsCancellationRequested)
            {
                TcpClient candidate = new();
                try
                {
                    await candidate.ConnectAsync(host, port, cancellationToken).ConfigureAwait(false);
                    NetworkConnection newConnection = new(0, candidate);

                    NetworkConnection? old = Interlocked.Exchange(ref connection, newConnection);
                    old?.Close();
                    Volatile.Write(ref connected, 1);

                    await InvokeConnectedAsync().ConfigureAwait(false);
                    _ = ReceiveLoopAsync(newConnection, cancellationToken);
                    return;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    candidate.Dispose();
                    return;
                }
                catch (Exception exception) when (exception is SocketException or IOException)
                {
                    candidate.Dispose();
                    if (!retry)
                        throw;

                    Console.Error.WriteLine($"[SocketClient] Connection to {host}:{port} failed: {exception.Message}. Retrying in {ReconnectDelay.TotalSeconds:0.##}s.");
                    try
                    {
                        await Task.Delay(ReconnectDelay, cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        return;
                    }
                }
            }
        }
        finally
        {
            connectLock.Release();
        }
    }

    private async Task ReceiveLoopAsync(NetworkConnection current, CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested && ReferenceEquals(Volatile.Read(ref connection), current))
            {
                byte[]? data = await current.ReceiveAsync(cancellationToken).ConfigureAwait(false);
                if (data is null)
                    break;

                NetworkPacket packet = PacketSerializer.Deserialize(data);
                if (handlers.TryGetValue(packet.Type, out Func<NetworkPacket, Task>? handler))
                    await handler(packet).ConfigureAwait(false);
                else
                    await InvokePacketReceivedAsync(packet).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (exception is IOException or SocketException or ObjectDisposedException)
        {
            if (!cancellationToken.IsCancellationRequested)
                Console.Error.WriteLine($"[SocketClient] Connection closed: {exception.Message}");
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"[SocketClient] Receive loop failed: {exception}");
        }
        finally
        {
            HandleConnectionLost(current);
        }
    }

    private void HandleConnectionLost(NetworkConnection current)
    {
        if (!ReferenceEquals(Interlocked.CompareExchange(ref connection, null, current), current))
            return;

        current.Close();
        if (Interlocked.Exchange(ref connected, 0) != 0)
            InvokeDisconnectedSafely();

        CancellationToken token;
        lock (stateLock)
        {
            if (!reconnectEnabled || lifetimeCancellation is null || lifetimeCancellation.IsCancellationRequested)
                return;

            token = lifetimeCancellation.Token;
            if (reconnectTask is { IsCompleted: false })
                return;

            reconnectTask = ReconnectAsync(token);
        }
    }

    private async Task ReconnectAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(ReconnectDelay, cancellationToken).ConfigureAwait(false);
            await ConnectLoopAsync(cancellationToken, retry: true).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"[SocketClient] Reconnect loop failed: {exception}");
        }
    }

    public void Disconnect()
    {
        lock (stateLock)
        {
            reconnectEnabled = false;
            lifetimeCancellation?.Cancel();
        }

        CloseCurrentConnection(notify: true);
    }

    private void CloseCurrentConnection(bool notify)
    {
        NetworkConnection? current = Interlocked.Exchange(ref connection, null);
        current?.Close();

        bool wasConnected = Interlocked.Exchange(ref connected, 0) != 0;
        if (notify && wasConnected)
            InvokeDisconnectedSafely();
    }

    private async Task InvokeConnectedAsync()
    {
        if (Connected is not { } callbacks)
            return;

        foreach (Func<Task> callback in callbacks.GetInvocationList())
        {
            try { await callback().ConfigureAwait(false); }
            catch (Exception exception)
            {
                Console.Error.WriteLine($"[SocketClient] Connected subscriber failed: {exception}");
            }
        }
    }

    private void InvokeDisconnectedSafely()
    {
        if (Disconnected is not { } callbacks)
            return;

        foreach (Action callback in callbacks.GetInvocationList())
        {
            try { callback(); }
            catch (Exception exception)
            {
                Console.Error.WriteLine($"[SocketClient] Disconnected subscriber failed: {exception}");
            }
        }
    }

    private async Task InvokePacketReceivedAsync(NetworkPacket packet)
    {
        if (PacketReceived is not { } callbacks)
            return;

        foreach (Func<NetworkPacket, Task> callback in callbacks.GetInvocationList())
        {
            try { await callback(packet).ConfigureAwait(false); }
            catch (Exception exception)
            {
                Console.Error.WriteLine($"[SocketClient] PacketReceived subscriber failed: {exception}");
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0)
            return;

        Disconnect();
        Task? pending;
        lock (stateLock)
            pending = reconnectTask;

        if (pending is not null)
            await pending.ConfigureAwait(false);

        lifetimeCancellation?.Dispose();
        connectLock.Dispose();
    }
}
