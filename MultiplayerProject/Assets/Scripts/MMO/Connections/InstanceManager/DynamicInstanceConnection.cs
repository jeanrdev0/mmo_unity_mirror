using System;
using System.Threading;
using System.Threading.Tasks;
using MMO.Unity.Connections.Instances;
using MMO.Unity.Core.Protocol;

namespace MMO.Unity.Connections.InstanceManager
{
    public sealed class DynamicInstanceConnection : IDisposable
    {
        private readonly InstanceEndpointConnection masterConnection;
        private readonly InstanceEndpointConnection managerConnection;

        public DynamicInstanceConnection(
            string instanceId,
            InstanceType instanceType,
            string advertisedHost,
            int mirrorPort,
            int maxPlayers,
            Func<int> playerCount,
            Func<InstanceState> state,
            Action<string> log)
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

            masterConnection = new InstanceEndpointConnection(
                "Instance->Master", CreateRegistration(), playerCount, state, log);
            managerConnection = new InstanceEndpointConnection(
                "Instance->InstanceManager", CreateRegistration(), playerCount, state, log);
        }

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
