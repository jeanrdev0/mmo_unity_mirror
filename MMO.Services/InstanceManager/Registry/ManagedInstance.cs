using MMO.Core.Enums;
using MMO.Core.Messages;

namespace MMO.InstanceManager.Registry;

public sealed class ManagedInstance
{
    public required int ConnectionId { get; init; }
    public required string InstanceId { get; init; }
    public required InstanceType InstanceType { get; init; }
    public required string Host { get; init; }
    public required int Port { get; init; }
    public required int MaxPlayers { get; init; }
    public InstanceState State { get; set; }
    public int Players { get; set; }
    public DateTimeOffset LastHeartbeat { get; set; } = DateTimeOffset.UtcNow;

    public InstanceRegisterMessage ToRegisterMessage() => new()
    {
        InstanceId = InstanceId,
        InstanceType = InstanceType,
        Host = Host,
        Port = Port,
        MaxPlayers = MaxPlayers,
        State = State
    };
}
