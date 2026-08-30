namespace MMO.Core.Messages;

public sealed class InstanceRegisterResultMessage
{
    public string InstanceId { get; set; } = string.Empty;
    public bool Success { get; set; }
    public string? Error { get; set; }
}
