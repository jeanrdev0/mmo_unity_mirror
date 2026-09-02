using MMO.Core.Enums;

namespace MMO.Core.Messages;

public sealed class InstanceLaunchRequestMessage
{
    public string RequestId { get; set; } = string.Empty;
    public InstanceType InstanceType { get; set; }
}
