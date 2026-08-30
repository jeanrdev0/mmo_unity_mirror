namespace MMO.Core.Messages;

public sealed class ServiceRegisterResultMessage
{
    public bool Success { get; set; }
    public string? Error { get; set; }
}
