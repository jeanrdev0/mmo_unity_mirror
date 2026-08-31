namespace MMO.Core.Messages;

public sealed class GameTicketValidateResultMessage
{
    public string RequestId { get; set; } = string.Empty;
    public bool Success { get; set; }
    public string? Error { get; set; }
    public long AccountId { get; set; }
    public long CharacterId { get; set; }
    public string CharacterName { get; set; } = string.Empty;
}
