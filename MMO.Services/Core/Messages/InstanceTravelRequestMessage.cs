using MMO.Core.Enums;

namespace MMO.Core.Messages;

public sealed class InstanceTravelRequestMessage
{
    public string RequestId { get; set; } = string.Empty;
    public long CharacterId { get; set; }
    public InstanceType DestinationType { get; set; }
}
