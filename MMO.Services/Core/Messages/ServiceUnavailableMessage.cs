namespace MMO.Core.Messages;

public sealed class ServiceUnavailableMessage
{
    public string Service { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
}
