namespace MMO.MasterServer.Registry;

public sealed class MasterClientConnection
{
    public required int GatewayConnectionId { get; init; }
    public long? AccountId { get; set; }
    public long? CharacterId { get; set; }
    public string? CharacterName { get; set; }
    public string? CurrentInstanceId { get; set; }
    public DateTimeOffset ConnectedAt { get; init; } = DateTimeOffset.UtcNow;
}
