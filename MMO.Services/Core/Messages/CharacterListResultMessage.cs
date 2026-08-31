namespace MMO.Core.Messages;

public sealed class CharacterListResultMessage
{
    public bool Success { get; set; }
    public string? Error { get; set; }
    public List<CharacterInfoMessage> Characters { get; set; } = [];
}
