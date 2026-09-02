namespace MMO.Core.Messages;

public sealed class InstanceLaunchResultMessage
{
    public string RequestId { get; set; } = string.Empty;
    public bool Success { get; set; }
    public string? Error { get; set; }
    public string? InstanceId { get; set; }
}
