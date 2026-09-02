using System;
using System.Threading;
using System.Threading.Tasks;
using MMO.Unity.Connections.Instances;
using MMO.Unity.Connections.Master;
using MMO.Unity.Core.Protocol;

namespace MMO.Unity.Connections.InstanceManager
{
    public sealed class DynamicInstanceConnection : IDisposable
    {
        private readonly WorldMasterConnection masterConnection;
        private readonly InstanceEndpointConnection managerConnection;

        public DynamicInstanceConnection(
            string instanceId,
            InstanceType instanceType,
            string advertisedHost,
            int mirrorPort,
            int maxPlayers,
            Func<int> playerCount,
            Func<InstanceState> state,
            Action<string> log,
            Action managerUnavailable,
            Action managerAvailable)
        {
            if (instanceType == InstanceType.World)
                throw new ArgumentException("World must use WorldMasterConnection.", nameof(instanceType));

            InstanceRegisterMessage CreateRegistration() => new InstanceRegisterMessage
            {
                InstanceId = instanceId,
                InstanceType = instanceType,
                Host = advertisedHost,
                Port = mirrorPort,
                MaxPlayers = maxPlayers,
                State = state()
            };

            masterConnection = new WorldMasterConnection(
                instanceId,
                advertisedHost,
                mirrorPort,
                maxPlayers,
                playerCount,
                state,
                log,
                instanceType,
                "Instance->Master");
            managerConnection = new InstanceEndpointConnection(
                "Instance->InstanceManager",
                CreateRegistration(),
                playerCount,
                state,
                log);

            managerConnection.Disconnected += () => managerUnavailable?.Invoke();
            managerConnection.Registered += () => managerAvailable?.Invoke();
        }

        public Task<GameTicketValidateResultMessage> ValidateTicketAsync(
            string ticket,
            CancellationToken cancellationToken) =>
            masterConnection.ValidateTicketAsync(ticket, cancellationToken);

        public Task<InstanceTravelResultMessage> RequestTravelAsync(
            long characterId,
            InstanceType destinationType,
            CancellationToken cancellationToken) =>
            masterConnection.RequestTravelAsync(characterId, destinationType, cancellationToken);

        public Task StartAsync(
            string masterHost,
            int masterPort,
            string managerHost,
            int managerPort,
            CancellationToken cancellationToken)
        {
            return Task.WhenAll(
                masterConnection.StartAsync(masterHost, masterPort, cancellationToken),
                managerConnection.StartAsync(managerHost, managerPort, cancellationToken));
        }

        public void Dispose()
        {
            masterConnection.Dispose();
            managerConnection.Dispose();
        }
    }
}
