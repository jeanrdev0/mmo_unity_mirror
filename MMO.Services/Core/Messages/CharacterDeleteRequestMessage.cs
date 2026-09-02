namespace MMO.Core.Messages;

public sealed class CharacterDeleteRequestMessage
{
    public long CharacterId { get; set; }
    public string Name { get; set; } = string.Empty;
}
