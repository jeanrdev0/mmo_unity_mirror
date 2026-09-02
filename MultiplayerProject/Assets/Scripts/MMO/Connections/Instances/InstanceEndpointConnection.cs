using System;
using System.Threading;
using System.Threading.Tasks;
using MMO.Unity.Core.Networking;
using MMO.Unity.Core.Protocol;

namespace MMO.Unity.Connections.Instances
{
    internal sealed class InstanceEndpointConnection : IDisposable
    {
        private readonly SocketClient client = new SocketClient();
        private readonly string endpointName;
        private readonly InstanceRegisterMessage registration;
        private readonly Func<int> playerCount;
        private readonly Func<InstanceState> state;
        private readonly Action<string> log;
        private readonly bool reconnect;
        private int registered;

        public event Action Registered;
        public event Action Disconnected;

        public InstanceEndpointConnection(
            string endpointName,
            InstanceRegisterMessage registration,
            Func<int> playerCount,
            Func<InstanceState> state,
            Action<string> log,
            bool reconnect = true)
        {
            this.endpointName = endpointName;
            this.registration = registration;
            this.playerCount = playerCount;
            this.state = state;
            this.log = log;
            this.reconnect = reconnect;

            client.Connected += OnConnectedAsync;
            client.Disconnected += OnDisconnected;
            client.RegisterHandler<InstanceRegisterResultMessage>(OnRegisterResultAsync);
        }

        public async Task StartAsync(string host, int port, CancellationToken cancellationToken)
        {
            _ = HeartbeatLoopAsync(cancellationToken);
            log?.Invoke($"[Unity/{endpointName}] Connecting to {host}:{port}...");
            await client.ConnectAsync(host, port, reconnect, cancellationToken);
        }

        public void RegisterHandler<T>(Func<T, Task> handler) => client.RegisterHandler(handler);

        public Task<bool> SendAsync<T>(T message, CancellationToken cancellationToken) =>
            client.SendAsync(message, cancellationToken);

        private async Task OnConnectedAsync()
        {
            Interlocked.Exchange(ref registered, 0);
            log?.Invoke($"[Unity/{endpointName}] Connected; registering '{registration.InstanceId}'...");
            registration.State = state();
            await client.SendAsync(registration, CancellationToken.None);
        }

        private Task OnRegisterResultAsync(InstanceRegisterResultMessage result)
        {
            if (!string.Equals(result.InstanceId, registration.InstanceId, StringComparison.OrdinalIgnoreCase))
                return Task.CompletedTask;

            if (result.Success)
            {
                Interlocked.Exchange(ref registered, 1);
                log?.Invoke($"[Unity/{endpointName}] Instance '{registration.InstanceId}' registered.");
                Registered?.Invoke();
            }
            else
            {
                log?.Invoke($"[Unity/{endpointName}] Registration rejected: {result.Error}");
                client.Disconnect();
            }

            return Task.CompletedTask;
        }

        private void OnDisconnected()
        {
            Interlocked.Exchange(ref registered, 0);
            log?.Invoke($"[Unity/{endpointName}] Disconnected.");
            Disconnected?.Invoke();
        }

        private async Task HeartbeatLoopAsync(CancellationToken cancellationToken)
        {
            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken);
                    if (Volatile.Read(ref registered) == 0) continue;

                    await client.SendAsync(new InstanceHeartbeatMessage
                    {
                        InstanceId = registration.InstanceId,
                        Players = Math.Max(0, playerCount()),
                        State = state()
                    }, cancellationToken);
                }
            }
            catch (OperationCanceledException)
            {
            }
        }

        public void Dispose() => client.Dispose();
    }
}
