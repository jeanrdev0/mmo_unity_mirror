using MMO.Core.Enums;

namespace MMO.Core.Messages;

public sealed class InstanceHeartbeatMessage
{
    public string InstanceId { get; set; } = string.Empty;
    public int Players { get; set; }
    public InstanceState State { get; set; }
}
