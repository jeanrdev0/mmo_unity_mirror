using System;
using System.Threading;
using System.Threading.Tasks;
using MMO.Unity.Connections.Instances;
using MMO.Unity.Core.Protocol;

namespace MMO.Unity.Connections.Master
{
    public sealed class WorldMasterConnection : IDisposable
    {
        private readonly InstanceEndpointConnection connection;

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
                "World→Master",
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
        }

        public Task StartAsync(string masterHost, int masterPort, CancellationToken cancellationToken) =>
            connection.StartAsync(masterHost, masterPort, cancellationToken);

        public void Dispose() => connection.Dispose();
    }
}
