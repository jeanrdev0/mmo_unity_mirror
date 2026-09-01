using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace MMO.Unity.Core.Networking
{
    public sealed class SocketClient : IDisposable
    {
        private readonly object stateLock = new object();
        private readonly object handlersLock = new object();
        private readonly Dictionary<string, Func<NetworkPacket, Task>> handlers =
            new Dictionary<string, Func<NetworkPacket, Task>>();
        private readonly SemaphoreSlim connectLock = new SemaphoreSlim(1, 1);

        private NetworkConnection connection;
        private CancellationTokenSource lifetimeCancellation;
        private string host;
        private int port;
        private bool reconnectEnabled;
        private int connected;
        private int reconnecting;
        private int disposed;

        public event Func<Task> Connected;
        public event Action Disconnected;
        public event Func<NetworkPacket, Task> PacketReceived;

        public bool IsConnected => Volatile.Read(ref connected) != 0;
        public TimeSpan ReconnectDelay { get; set; } = TimeSpan.FromSeconds(3);

        public void RegisterHandler<T>(Func<T, Task> handler)
        {
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            string type = typeof(T).Name;
            lock (handlersLock)
            {
                if (handlers.ContainsKey(type))
                    throw new InvalidOperationException($"A handler for '{type}' is already registered.");
                handlers[type] = packet => handler(PacketSerializer.DeserializeMessage<T>(packet));
            }
        }

        public async Task ConnectAsync(
            string targetHost,
            int targetPort,
            bool reconnect,
            CancellationToken cancellationToken)
        {
            if (Volatile.Read(ref disposed) != 0) throw new ObjectDisposedException(nameof(SocketClient));
            if (string.IsNullOrWhiteSpace(targetHost)) throw new ArgumentException("Host is required.", nameof(targetHost));
            if (targetPort <= 0 || targetPort > ushort.MaxValue) throw new ArgumentOutOfRangeException(nameof(targetPort));

            CancellationToken token;
            lock (stateLock)
            {
                host = targetHost;
                port = targetPort;
                reconnectEnabled = reconnect;
                lifetimeCancellation?.Cancel();
                lifetimeCancellation?.Dispose();
                lifetimeCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                token = lifetimeCancellation.Token;
            }

            CloseCurrentConnection(false);
            await ConnectLoopAsync(token, reconnect);
        }

        public Task<bool> SendAsync<T>(T message, CancellationToken cancellationToken)
        {
            return SendAsync(message, null, cancellationToken);
        }

        public async Task<bool> SendAsync<T>(T message, string requestId, CancellationToken cancellationToken)
        {
            NetworkConnection current = Volatile.Read(ref connection);
            if (current == null || current.IsClosed || !IsConnected) return false;

            try
            {
                await current.SendAsync(message, requestId, cancellationToken);
                return true;
            }
            catch (Exception exception) when (
                exception is IOException || exception is SocketException || exception is ObjectDisposedException)
            {
                HandleConnectionLost(current);
                return false;
            }
        }

        public async Task<bool> SendPacketAsync(NetworkPacket packet, CancellationToken cancellationToken)
        {
            NetworkConnection current = Volatile.Read(ref connection);
            if (current == null || current.IsClosed || !IsConnected) return false;
            try
            {
                await current.SendPacketAsync(packet, cancellationToken);
                return true;
            }
            catch (Exception exception) when (
                exception is IOException || exception is SocketException || exception is ObjectDisposedException)
            {
                HandleConnectionLost(current);
                return false;
            }
        }

        private async Task ConnectLoopAsync(CancellationToken cancellationToken, bool retry)
        {
            await connectLock.WaitAsync(cancellationToken);
            try
            {
                if (IsConnected) return;

                while (!cancellationToken.IsCancellationRequested)
                {
                    TcpClient candidate = new TcpClient();
                    try
                    {
                        using (cancellationToken.Register(candidate.Close))
                            await candidate.ConnectAsync(host, port);

                        if (cancellationToken.IsCancellationRequested)
                        {
                            candidate.Close();
                            return;
                        }

                        NetworkConnection current = new NetworkConnection(candidate);
                        NetworkConnection previous = Interlocked.Exchange(ref connection, current);
                        previous?.Dispose();
                        Volatile.Write(ref connected, 1);

                        await InvokeConnectedAsync();
                        _ = ReceiveLoopAsync(current, cancellationToken);
                        return;
                    }
                    catch (Exception exception) when (
                        exception is SocketException || exception is ObjectDisposedException)
                    {
                        candidate.Close();
                        if (cancellationToken.IsCancellationRequested) return;
                        if (!retry) throw;

                        try
                        {
                            await Task.Delay(ReconnectDelay, cancellationToken);
                        }
                        catch (OperationCanceledException)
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
                    byte[] payload = await current.ReceiveAsync(cancellationToken);
                    if (payload == null) break;

                    NetworkPacket packet = PacketSerializer.Deserialize(payload);
                    Func<NetworkPacket, Task> handler = null;
                    lock (handlersLock) handlers.TryGetValue(packet.Type, out handler);

                    if (handler != null) await handler(packet);
                    else await InvokePacketReceivedAsync(packet);
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception) when (
                exception is IOException || exception is SocketException || exception is ObjectDisposedException)
            {
            }
            finally
            {
                HandleConnectionLost(current);
            }
        }

        private void HandleConnectionLost(NetworkConnection current)
        {
            if (!ReferenceEquals(Interlocked.CompareExchange(ref connection, null, current), current)) return;
            current.Dispose();
            if (Interlocked.Exchange(ref connected, 0) != 0) InvokeDisconnected();

            CancellationToken token;
            lock (stateLock)
            {
                if (!reconnectEnabled || lifetimeCancellation == null || lifetimeCancellation.IsCancellationRequested) return;
                token = lifetimeCancellation.Token;
            }

            if (Interlocked.CompareExchange(ref reconnecting, 1, 0) == 0)
                _ = ReconnectAsync(token);
        }

        private async Task ReconnectAsync(CancellationToken cancellationToken)
        {
            try
            {
                await Task.Delay(ReconnectDelay, cancellationToken);
                await ConnectLoopAsync(cancellationToken, true);
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                Interlocked.Exchange(ref reconnecting, 0);
                ScheduleReconnectIfNeeded();
            }
        }

        private void ScheduleReconnectIfNeeded()
        {
            CancellationToken token;
            lock (stateLock)
            {
                if (IsConnected || !reconnectEnabled || lifetimeCancellation == null ||
                    lifetimeCancellation.IsCancellationRequested)
                {
                    return;
                }
                token = lifetimeCancellation.Token;
            }

            if (Interlocked.CompareExchange(ref reconnecting, 1, 0) == 0)
                _ = ReconnectAsync(token);
        }

        private async Task InvokeConnectedAsync()
        {
            Func<Task> callbacks = Connected;
            if (callbacks == null) return;
            foreach (Func<Task> callback in callbacks.GetInvocationList()) await callback();
        }

        private async Task InvokePacketReceivedAsync(NetworkPacket packet)
        {
            Func<NetworkPacket, Task> callbacks = PacketReceived;
            if (callbacks == null) return;
            foreach (Func<NetworkPacket, Task> callback in callbacks.GetInvocationList()) await callback(packet);
        }

        private void InvokeDisconnected()
        {
            Action callbacks = Disconnected;
            if (callbacks == null) return;
            foreach (Action callback in callbacks.GetInvocationList()) callback();
        }

        public void Disconnect()
        {
            lock (stateLock)
            {
                reconnectEnabled = false;
                lifetimeCancellation?.Cancel();
            }
            CloseCurrentConnection(true);
        }

        private void CloseCurrentConnection(bool notify)
        {
            NetworkConnection current = Interlocked.Exchange(ref connection, null);
            current?.Dispose();
            bool wasConnected = Interlocked.Exchange(ref connected, 0) != 0;
            if (notify && wasConnected) InvokeDisconnected();
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            Disconnect();
            lifetimeCancellation?.Dispose();
        }
    }
}
