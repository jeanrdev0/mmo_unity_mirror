using System;
using System.Threading;
using System.Threading.Tasks;
using MMO.Unity.Core.Networking;
using MMO.Unity.Core.Protocol;

namespace MMO.Unity.Connections.Gateway
{
    public sealed class GatewayConnection : IDisposable
    {
        private readonly SocketClient client = new SocketClient();
        private readonly Action<string> log;

        public bool IsConnected => client.IsConnected;
        public event Action<LoginResultMessage> LoginResult;

        public GatewayConnection(Action<string> log)
        {
            this.log = log;
            client.Connected += OnConnectedAsync;
            client.Disconnected += () => log?.Invoke("[Unity/Gateway] Disconnected.");
            client.RegisterHandler<LoginResultMessage>(OnLoginResultAsync);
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

        public Task<bool> LoginAsync(string username, string password, CancellationToken cancellationToken)
        {
            return client.SendAsync(new LoginRequestMessage
            {
                Username = username,
                Password = password
            }, Guid.NewGuid().ToString("N"), cancellationToken);
        }

        private Task OnConnectedAsync()
        {
            log?.Invoke("[Unity/Gateway] Connected.");
            return Task.CompletedTask;
        }

        private Task OnLoginResultAsync(LoginResultMessage result)
        {
            LoginResult?.Invoke(result);
            return Task.CompletedTask;
        }

        public void Dispose() => client.Dispose();
    }
}
