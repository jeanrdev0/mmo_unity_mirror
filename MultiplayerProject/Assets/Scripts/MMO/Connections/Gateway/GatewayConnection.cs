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
        public event Action<CharacterListResultMessage> CharacterListResult;
        public event Action<CharacterCreateResultMessage> CharacterCreateResult;
        public event Action<CharacterDeleteResultMessage> CharacterDeleteResult;
        public event Action<CharacterSelectResultMessage> CharacterSelectResult;
        public event Action<GatewayStatusMessage> StatusReceived;
        public event Action Disconnected;

        public GatewayConnection(Action<string> log)
        {
            this.log = log;
            client.Connected += OnConnectedAsync;
            client.Disconnected += OnDisconnected;
            client.RegisterHandler<LoginResultMessage>(OnLoginResultAsync);
            client.RegisterHandler<CharacterListResultMessage>(OnCharacterListResultAsync);
            client.RegisterHandler<CharacterCreateResultMessage>(OnCharacterCreateResultAsync);
            client.RegisterHandler<CharacterDeleteResultMessage>(OnCharacterDeleteResultAsync);
            client.RegisterHandler<CharacterSelectResultMessage>(OnCharacterSelectResultAsync);
            client.RegisterHandler<GatewayStatusMessage>(OnStatusReceivedAsync);
        }

        public Task StartAsync(string host, int port, CancellationToken cancellationToken)
        {
            log?.Invoke($"[Unity/Gateway] Connecting to {host}:{port}...");
            return client.ConnectAsync(host, port, false, cancellationToken);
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

        public Task<bool> RequestCharactersAsync(CancellationToken cancellationToken)
        {
            return client.SendAsync(new CharacterListRequestMessage(), Guid.NewGuid().ToString("N"), cancellationToken);
        }

        public Task<bool> CreateCharacterAsync(string name, CancellationToken cancellationToken)
        {
            return client.SendAsync(new CharacterCreateRequestMessage { Name = name }, Guid.NewGuid().ToString("N"), cancellationToken);
        }

        public Task<bool> SelectCharacterAsync(long characterId, CancellationToken cancellationToken)
        {
            return client.SendAsync(new CharacterSelectRequestMessage { CharacterId = characterId }, Guid.NewGuid().ToString("N"), cancellationToken);
        }

        public Task<bool> DeleteCharacterAsync(
            long characterId,
            string confirmationName,
            CancellationToken cancellationToken)
        {
            return client.SendAsync(new CharacterDeleteRequestMessage
            {
                CharacterId = characterId,
                Name = confirmationName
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

        private Task OnCharacterListResultAsync(CharacterListResultMessage result)
        {
            CharacterListResult?.Invoke(result);
            return Task.CompletedTask;
        }

        private Task OnCharacterCreateResultAsync(CharacterCreateResultMessage result)
        {
            CharacterCreateResult?.Invoke(result);
            return Task.CompletedTask;
        }

        private Task OnCharacterDeleteResultAsync(CharacterDeleteResultMessage result)
        {
            CharacterDeleteResult?.Invoke(result);
            return Task.CompletedTask;
        }

        private Task OnCharacterSelectResultAsync(CharacterSelectResultMessage result)
        {
            CharacterSelectResult?.Invoke(result);
            return Task.CompletedTask;
        }

        private Task OnStatusReceivedAsync(GatewayStatusMessage status)
        {
            StatusReceived?.Invoke(status);
            return Task.CompletedTask;
        }

        private void OnDisconnected()
        {
            log?.Invoke("[Unity/Gateway] Disconnected.");
            Disconnected?.Invoke();
        }

        public void Dispose() => client.Dispose();
    }
}
