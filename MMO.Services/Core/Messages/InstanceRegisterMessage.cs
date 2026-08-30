using MMO.Core.Enums;

namespace MMO.Core.Messages;

public sealed class InstanceRegisterMessage
{
    public string InstanceId { get; set; } = string.Empty;
    public InstanceType InstanceType { get; set; }
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; }
    public int MaxPlayers { get; set; }
    public InstanceState State { get; set; } = InstanceState.Starting;
}
