namespace MMO.Core.Messages;

public sealed class CharacterSelectResultMessage
{
    public bool Success { get; set; }
    public string? Error { get; set; }
    public CharacterInfoMessage? Character { get; set; }
}
