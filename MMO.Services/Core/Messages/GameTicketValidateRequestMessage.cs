namespace MMO.Core.Messages;

public sealed class GameTicketValidateRequestMessage
{
    public string RequestId { get; set; } = string.Empty;
    public string Ticket { get; set; } = string.Empty;
}
