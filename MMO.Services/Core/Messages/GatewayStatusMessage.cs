namespace MMO.Core.Messages;

public sealed class GatewayStatusMessage
{
    public bool Ready { get; set; }
    public string Message { get; set; } = string.Empty;
}
