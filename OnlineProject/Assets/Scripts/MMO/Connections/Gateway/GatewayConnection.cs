using System;
using System.Threading;
using System.Threading.Tasks;
using MMO.Unity.Core.Networking;

namespace MMO.Unity.Connections.Gateway
{
    public sealed class GatewayConnection : IDisposable
    {
        private readonly SocketClient client = new SocketClient();
        private readonly Action<string> log;

        public bool IsConnected => client.IsConnected;

        public GatewayConnection(Action<string> log)
        {
            this.log = log;
            client.Connected += OnConnectedAsync;
            client.Disconnected += () => log?.Invoke("[Unity/Gateway] Disconnected.");
        }

        public Task StartAsync(string host, int port, CancellationToken cancellationToken)
        {
            log?.Invoke($"[Unity/Gateway] Connecting to {host}:{port}...");
            return client.ConnectAsync(host, port, true, cancellationToken);
        }

        public Task<bool> SendAsync<T>(T message, string requestId, CancellationToken cancellationToken)
        {
            return client.SendAsync(message, requestId, cancellationToken);
        }

        private Task OnConnectedAsync()
        {
            log?.Invoke("[Unity/Gateway] Connected.");
            return Task.CompletedTask;
        }

        public void Dispose() => client.Dispose();
    }
}
