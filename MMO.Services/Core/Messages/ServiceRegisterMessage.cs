using MMO.Core.Enums;

namespace MMO.Core.Messages;

public sealed class ServiceRegisterMessage
{
    public string ServiceId { get; set; } = string.Empty;
    public ServiceType ServiceType { get; set; }
}
