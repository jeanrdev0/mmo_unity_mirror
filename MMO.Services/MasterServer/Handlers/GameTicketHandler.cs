using MMO.Core.Messages;
using MMO.Core.Networking;
using MMO.MasterServer.Registry;

namespace MMO.MasterServer.Handlers;

public sealed class GameTicketHandler(
    SocketServer server,
    InstanceRegistry instances,
    ClientRegistry clients,
    GameTicketRegistry tickets)
{
    public void Register() => server.RegisterHandler<GameTicketValidateRequestMessage>(ValidateAsync);

    private async Task ValidateAsync(int connectionId, GameTicketValidateRequestMessage request)
    {
        InstanceConnection? instance = instances.GetByOwner(connectionId);
        GameTicket? ticket = null;
        bool valid = instance is not null && tickets.TryConsume(request.Ticket, instance.InstanceId, out ticket);

        if (valid && ticket is not null)
        {
            MasterClientConnection? client = clients.GetByGatewayConnection(ticket.GatewayConnectionId);
            valid = client?.AccountId == ticket.AccountId && client.CharacterId == ticket.CharacterId &&
                    clients.TrySetCurrentInstance(ticket.GatewayConnectionId, instance!.InstanceId);
        }

        await server.SendAsync(connectionId, new GameTicketValidateResultMessage
        {
            RequestId = request.RequestId,
            Success = valid,
            Error = valid ? null : "Invalid or expired game ticket.",
            AccountId = valid ? ticket!.AccountId : 0,
            CharacterId = valid ? ticket!.CharacterId : 0,
            CharacterName = valid ? ticket!.CharacterName : string.Empty
        }).ConfigureAwait(false);
    }
}
