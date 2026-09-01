using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MMO.Unity.Connections.Instances;
using MMO.Unity.Core.Protocol;

namespace MMO.Unity.Connections.Master
{
    public sealed class WorldMasterConnection : IDisposable
    {
        private readonly InstanceEndpointConnection connection;
        private readonly object requestsLock = new object();
        private readonly Dictionary<string, TaskCompletionSource<GameTicketValidateResultMessage>> requests =
            new Dictionary<string, TaskCompletionSource<GameTicketValidateResultMessage>>();

        public WorldMasterConnection(
            string instanceId,
            string advertisedHost,
            int mirrorPort,
            int maxPlayers,
            Func<int> playerCount,
            Func<InstanceState> state,
            Action<string> log)
        {
            connection = new InstanceEndpointConnection(
                "World->Master",
                new InstanceRegisterMessage
                {
                    InstanceId = instanceId,
                    InstanceType = InstanceType.World,
                    Host = advertisedHost,
                    Port = mirrorPort,
                    MaxPlayers = maxPlayers,
                    State = state()
                },
                playerCount,
                state,
                log);
            connection.RegisterHandler<GameTicketValidateResultMessage>(OnTicketResultAsync);
        }

        public Task StartAsync(string masterHost, int masterPort, CancellationToken cancellationToken) =>
            connection.StartAsync(masterHost, masterPort, cancellationToken);

        public async Task<GameTicketValidateResultMessage> ValidateTicketAsync(
            string ticket,
            CancellationToken cancellationToken)
        {
            string requestId = Guid.NewGuid().ToString("N");
            TaskCompletionSource<GameTicketValidateResultMessage> completion =
                new TaskCompletionSource<GameTicketValidateResultMessage>();
            lock (requestsLock) requests[requestId] = completion;

            try
            {
                bool sent = await connection.SendAsync(new GameTicketValidateRequestMessage
                {
                    RequestId = requestId,
                    Ticket = ticket
                }, cancellationToken);
                if (!sent) return Failed("Master is unavailable.");

                Task timeout = Task.Delay(TimeSpan.FromSeconds(10), cancellationToken);
                Task completed = await Task.WhenAny(completion.Task, timeout);
                if (completed != completion.Task) return Failed("Ticket validation timed out.");
                return await completion.Task;
            }
            finally
            {
                lock (requestsLock) requests.Remove(requestId);
            }
        }

        private Task OnTicketResultAsync(GameTicketValidateResultMessage result)
        {
            TaskCompletionSource<GameTicketValidateResultMessage> completion;
            lock (requestsLock) requests.TryGetValue(result.RequestId, out completion);
            completion?.TrySetResult(result);
            return Task.CompletedTask;
        }

        private static GameTicketValidateResultMessage Failed(string error) =>
            new GameTicketValidateResultMessage { Error = error };

        public void Dispose() => connection.Dispose();
    }
}
