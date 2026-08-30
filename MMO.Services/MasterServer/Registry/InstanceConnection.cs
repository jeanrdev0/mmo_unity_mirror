using MMO.Core.Enums;

namespace MMO.MasterServer.Registry;

public sealed class InstanceConnection
{
    public required string InstanceId { get; init; }
    public required InstanceType InstanceType { get; init; }
    public required string Host { get; set; }
    public required int Port { get; set; }
    public required int MaxPlayers { get; set; }
    public required int OwnerConnectionId { get; init; }
    public InstanceState State { get; set; }
    public int Players { get; set; }
    public DateTimeOffset LastHeartbeat { get; set; } = DateTimeOffset.UtcNow;
}
