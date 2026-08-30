namespace MMO.Core.Messages;

public sealed class GatewayClientSyncMessage
{
    public List<int> ConnectionIds { get; set; } = [];
}
