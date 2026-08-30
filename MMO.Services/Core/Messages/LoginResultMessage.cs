namespace MMO.Core.Messages;

public sealed class LoginResultMessage
{
    public bool Success { get; set; }
    public long? AccountId { get; set; }
    public string? Error { get; set; }
}
