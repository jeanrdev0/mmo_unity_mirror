using MMO.Core.Enums;
using MMO.Core.Messages;
using MMO.Core.Networking;
using MMO.MasterServer.Registry;

namespace MMO.MasterServer.Handlers;

public sealed class InstanceTravelHandler(
    SocketServer server,
    InstanceRegistry instances,
    ClientRegistry clients,
    GameTicketRegistry tickets,
    InstanceAllocationService allocation)
{
    public void Register() => server.RegisterHandler<InstanceTravelRequestMessage>(TravelAsync);

    private async Task TravelAsync(int connectionId, InstanceTravelRequestMessage request)
    {
        InstanceConnection? source = instances.GetByOwner(connectionId);
        if (source is null)
        {
            await SendFailureAsync(connectionId, request.RequestId, "Travel requests must come from a registered instance.");
            return;
        }

        if (request.DestinationType is not (InstanceType.World or InstanceType.Dungeon))
        {
            await SendFailureAsync(connectionId, request.RequestId, "This destination is not available.");
            return;
        }

        if (source.InstanceType == request.DestinationType)
        {
            await SendFailureAsync(connectionId, request.RequestId, "Character is already in this destination type.");
            return;
        }

        MasterClientConnection? client = clients.GetByCharacter(request.CharacterId);
        if (client?.AccountId is not long accountId || client.CharacterId is not long characterId ||
            !string.Equals(client.CurrentInstanceId, source.InstanceId, StringComparison.OrdinalIgnoreCase))
        {
            await SendFailureAsync(connectionId, request.RequestId, "Character is not registered in the source instance.");
            return;
        }

        InstanceAllocationResult destination = await allocation
            .GetOrStartAsync(request.DestinationType)
            .ConfigureAwait(false);
        if (!destination.Success)
        {
            await SendFailureAsync(connectionId, request.RequestId, destination.Error ?? "Destination is unavailable.");
            return;
        }

        InstanceConnection target = destination.Instance!;
        string ticket = tickets.Issue(
            client.GatewayConnectionId,
            accountId,
            characterId,
            client.CharacterName ?? "Player",
            target.InstanceId);

        await server.SendAsync(connectionId, new InstanceTravelResultMessage
        {
            RequestId = request.RequestId,
            Success = true,
            Ticket = ticket,
            InstanceId = target.InstanceId,
            ServerHost = target.Host,
            ServerPort = target.Port,
            SceneName = GetSceneName(target.InstanceType)
        }).ConfigureAwait(false);
    }

    private Task<bool> SendFailureAsync(int connectionId, string requestId, string error) =>
        server.SendAsync(connectionId, new InstanceTravelResultMessage
        {
            RequestId = requestId,
            Error = error
        });

    private static string GetSceneName(InstanceType instanceType) => instanceType switch
    {
        InstanceType.World => "World",
        InstanceType.Dungeon => "Dungeon",
        _ => instanceType.ToString()
    };
}
