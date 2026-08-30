using MMO.Core.Networking;

namespace MMO.Core.Messages;

public sealed class GatewayPacket
{
    public int ConnectionId { get; set; }
    public NetworkPacket Packet { get; set; } = new();
}
