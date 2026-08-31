using System;
using Mirror;
using MMO.Unity.Core.Protocol;
using UnityEngine;

public struct GameAuthRequest : NetworkMessage
{
    public string Ticket;
}

public struct GameAuthResponse : NetworkMessage
{
    public bool Success;
    public string Error;
    public long AccountId;
    public long CharacterId;
    public string CharacterName;
}

public sealed class GameAuthenticationData
{
    public long AccountId;
    public long CharacterId;
    public string CharacterName;
}

public class MMO_Authenticator : NetworkAuthenticator
{
    private string ticket;

    public void SetTicket(string value) => ticket = value;

    public override void OnStartServer() =>
        NetworkServer.RegisterHandler<GameAuthRequest>(OnServerAuthRequest, false);

    public override void OnStopServer() => NetworkServer.UnregisterHandler<GameAuthRequest>();

    public override void OnStartClient() => NetworkClient.RegisterHandler<GameAuthResponse>(OnClientAuthResponse, false);

    public override void OnStopClient() => NetworkClient.UnregisterHandler<GameAuthResponse>();

    public override void OnClientAuthenticate()
    {
        if (string.IsNullOrWhiteSpace(ticket))
        {
            ClientReject();
            return;
        }
        NetworkClient.Send(new GameAuthRequest { Ticket = ticket });
    }

    private async void OnServerAuthRequest(NetworkConnectionToClient connection, GameAuthRequest request)
    {
        GameTicketValidateResultMessage result;
        try
        {
            MMO_NetworkManager manager = MMO_NetworkManager.singleton;
            result = manager == null
                ? new GameTicketValidateResultMessage { Error = "World is not initialized." }
                : await manager.ValidateGameTicketAsync(request.Ticket);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            result = new GameTicketValidateResultMessage { Error = "Ticket validation failed." };
        }

        if (!result.Success)
        {
            connection.Send(new GameAuthResponse { Error = result.Error });
            ServerReject(connection);
            return;
        }

        connection.authenticationData = new GameAuthenticationData
        {
            AccountId = result.AccountId,
            CharacterId = result.CharacterId,
            CharacterName = result.CharacterName
        };
        connection.Send(new GameAuthResponse
        {
            Success = true,
            AccountId = result.AccountId,
            CharacterId = result.CharacterId,
            CharacterName = result.CharacterName
        });
        ServerAccept(connection);
    }

    private void OnClientAuthResponse(GameAuthResponse response)
    {
        ticket = null;
        if (!response.Success)
        {
            Debug.LogError($"World authentication rejected: {response.Error}");
            ClientReject();
            return;
        }

        NetworkClient.connection.authenticationData = new GameAuthenticationData
        {
            AccountId = response.AccountId,
            CharacterId = response.CharacterId,
            CharacterName = response.CharacterName
        };
        ClientAccept();
    }
}
