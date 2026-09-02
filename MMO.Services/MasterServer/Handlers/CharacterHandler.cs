using MMO.Core.Messages;
using MMO.Core.Networking;
using MMO.MasterServer.Data;
using MMO.MasterServer.Data.Entities;
using MMO.MasterServer.Registry;

namespace MMO.MasterServer.Handlers;

public sealed class CharacterHandler(
    GatewayClientConnectionHandler gateway,
    ClientRegistry clients,
    AccountRepository accounts,
    InstanceRegistry instances,
    GameTicketRegistry tickets)
{
    public void Register() => gateway.PacketReceived += OnPacketReceivedAsync;

    private Task OnPacketReceivedAsync(MasterClientConnection client, NetworkPacket packet) => packet.Type switch
    {
        nameof(CharacterListRequestMessage) => ListAsync(client, packet.RequestId),
        nameof(CharacterCreateRequestMessage) => CreateAsync(client, packet),
        nameof(CharacterDeleteRequestMessage) => DeleteAsync(client, packet),
        nameof(CharacterSelectRequestMessage) => SelectAsync(client, packet),
        _ => Task.CompletedTask
    };

    private async Task ListAsync(MasterClientConnection client, string? requestId)
    {
        if (client.AccountId is not long accountId)
        {
            await SendAsync(client, new CharacterListResultMessage { Error = "Authentication required." }, requestId);
            return;
        }

        List<Character> characters = await accounts.GetCharactersAsync(accountId).ConfigureAwait(false);
        await SendAsync(client, new CharacterListResultMessage
        {
            Success = true,
            Characters = characters.Select(ToMessage).ToList()
        }, requestId).ConfigureAwait(false);
    }

    private async Task DeleteAsync(MasterClientConnection client, NetworkPacket packet)
    {
        CharacterDeleteRequestMessage request = PacketSerializer.DeserializeMessage<CharacterDeleteRequestMessage>(packet);
        CharacterDeleteResultMessage result = new() { CharacterId = request.CharacterId };

        if (client.AccountId is not long accountId)
        {
            result.Error = "Authentication required.";
        }
        else if (request.CharacterId <= 0 || string.IsNullOrWhiteSpace(request.Name))
        {
            result.Error = "Invalid character deletion request.";
        }
        else if (clients.GetByCharacter(request.CharacterId) is not null)
        {
            result.Error = "A connected character cannot be deleted.";
        }
        else
        {
            CharacterDeleteOutcome outcome = await accounts
                .DeleteCharacterAsync(accountId, request.CharacterId, request.Name)
                .ConfigureAwait(false);
            result.Success = outcome == CharacterDeleteOutcome.Deleted;
            result.Error = outcome switch
            {
                CharacterDeleteOutcome.NotFound => "Character does not belong to this account or was already deleted.",
                CharacterDeleteOutcome.NameMismatch => "The confirmation name does not match the character name.",
                _ => null
            };
        }

        await SendAsync(client, result, packet.RequestId).ConfigureAwait(false);
    }

    private async Task CreateAsync(MasterClientConnection client, NetworkPacket packet)
    {
        if (client.AccountId is not long accountId)
        {
            await SendAsync(client, new CharacterCreateResultMessage { Error = "Authentication required." }, packet.RequestId);
            return;
        }

        CharacterCreateRequestMessage request = PacketSerializer.DeserializeMessage<CharacterCreateRequestMessage>(packet);
        string name = request.Name.Trim();
        if (name.Length is < 3 or > 16 || name.Any(character => !char.IsLetterOrDigit(character)))
        {
            await SendAsync(client, new CharacterCreateResultMessage
            {
                Error = "Name must contain 3 to 16 letters or numbers."
            }, packet.RequestId);
            return;
        }

        (Character? character, bool nameTaken) = await accounts.CreateCharacterAsync(accountId, name).ConfigureAwait(false);
        await SendAsync(client, new CharacterCreateResultMessage
        {
            Success = character is not null,
            Error = nameTaken ? "Character name is already in use." : null,
            Character = character is null ? null : ToMessage(character)
        }, packet.RequestId).ConfigureAwait(false);
    }

    private async Task SelectAsync(MasterClientConnection client, NetworkPacket packet)
    {
        if (client.AccountId is not long accountId)
        {
            await SendAsync(client, new CharacterSelectResultMessage { Error = "Authentication required." }, packet.RequestId);
            return;
        }

        CharacterSelectRequestMessage request = PacketSerializer.DeserializeMessage<CharacterSelectRequestMessage>(packet);
        Character? character = await accounts.GetCharacterAsync(accountId, request.CharacterId).ConfigureAwait(false);
        InstanceConnection? world = character is null ? null : instances.GetAvailableWorld();
        bool selected = character is not null && world is not null &&
            clients.TrySetCharacter(client.GatewayConnectionId, character.Id, character.Name);
        string? ticket = !selected ? null : tickets.Issue(
            client.GatewayConnectionId,
            accountId,
            character!.Id,
            character!.Name,
            world!.InstanceId);

        await SendAsync(client, new CharacterSelectResultMessage
        {
            Success = selected && world is not null,
            Error = character is null ? "Character does not belong to this account."
                : world is null ? "World server is unavailable."
                : !selected ? "Character is already connected." : null,
            Character = selected && world is not null ? ToMessage(character!) : null,
            Ticket = ticket,
            InstanceId = world?.InstanceId,
            ServerHost = world?.Host,
            ServerPort = world?.Port ?? 0,
            SceneName = world is null ? null : "World"
        }, packet.RequestId).ConfigureAwait(false);
    }

    private Task<bool> SendAsync<T>(MasterClientConnection client, T result, string? requestId) =>
        gateway.SendAsync(client, PacketSerializer.CreatePacket(result, requestId));

    private static CharacterInfoMessage ToMessage(Character character) => new()
    {
        CharacterId = character.Id,
        Name = character.Name
    };
}
