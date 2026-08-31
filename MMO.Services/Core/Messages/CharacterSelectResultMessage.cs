namespace MMO.Core.Messages;

public sealed class CharacterSelectResultMessage
{
    public bool Success { get; set; }
    public string? Error { get; set; }
    public CharacterInfoMessage? Character { get; set; }
    public string? Ticket { get; set; }
    public string? InstanceId { get; set; }
    public string? ServerHost { get; set; }
    public int ServerPort { get; set; }
    public string? SceneName { get; set; }
}
