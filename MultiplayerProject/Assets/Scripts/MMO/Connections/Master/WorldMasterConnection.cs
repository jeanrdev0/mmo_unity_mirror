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
        private readonly Dictionary<string, TaskCompletionSource<InstanceTravelResultMessage>> travelRequests =
            new Dictionary<string, TaskCompletionSource<InstanceTravelResultMessage>>();

        public WorldMasterConnection(
            string instanceId,
            string advertisedHost,
            int mirrorPort,
            int maxPlayers,
            Func<int> playerCount,
            Func<InstanceState> state,
            Action<string> log,
            InstanceType instanceType = InstanceType.World,
            string endpointName = "World->Master",
            bool reconnect = true)
        {
            connection = new InstanceEndpointConnection(
                endpointName,
                new InstanceRegisterMessage
                {
                    InstanceId = instanceId,
                    InstanceType = instanceType,
                    Host = advertisedHost,
                    Port = mirrorPort,
                    MaxPlayers = maxPlayers,
                    State = state()
                },
                playerCount,
                state,
                log,
                reconnect);
            connection.RegisterHandler<GameTicketValidateResultMessage>(OnTicketResultAsync);
            connection.RegisterHandler<InstanceTravelResultMessage>(OnTravelResultAsync);
        }

        public event Action Disconnected
        {
            add => connection.Disconnected += value;
            remove => connection.Disconnected -= value;
        }

        public async Task<InstanceTravelResultMessage> RequestTravelAsync(
            long characterId,
            InstanceType destinationType,
            CancellationToken cancellationToken)
        {
            string requestId = Guid.NewGuid().ToString("N");
            TaskCompletionSource<InstanceTravelResultMessage> completion =
                new TaskCompletionSource<InstanceTravelResultMessage>();
            lock (requestsLock) travelRequests[requestId] = completion;

            try
            {
                bool sent = await connection.SendAsync(new InstanceTravelRequestMessage
                {
                    RequestId = requestId,
                    CharacterId = characterId,
                    DestinationType = destinationType
                }, cancellationToken);
                if (!sent) return TravelFailed("Master is unavailable.");

                Task timeout = Task.Delay(TimeSpan.FromSeconds(90), cancellationToken);
                Task completed = await Task.WhenAny(completion.Task, timeout);
                if (completed != completion.Task) return TravelFailed("Travel request timed out.");
                return await completion.Task;
            }
            finally
            {
                lock (requestsLock) travelRequests.Remove(requestId);
            }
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

        private Task OnTravelResultAsync(InstanceTravelResultMessage result)
        {
            TaskCompletionSource<InstanceTravelResultMessage> completion;
            lock (requestsLock) travelRequests.TryGetValue(result.RequestId, out completion);
            completion?.TrySetResult(result);
            return Task.CompletedTask;
        }

        private static GameTicketValidateResultMessage Failed(string error) =>
            new GameTicketValidateResultMessage { Error = error };

        private static InstanceTravelResultMessage TravelFailed(string error) =>
            new InstanceTravelResultMessage { Error = error };

        public void Dispose() => connection.Dispose();
    }
}
