namespace MMO.Core.Messages;

public sealed class CharacterDeleteResultMessage
{
    public bool Success { get; set; }
    public string? Error { get; set; }
    public long CharacterId { get; set; }
}
