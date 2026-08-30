using MMO.Core.Messages;
using MMO.Core.Networking;
using MMO.MasterServer.Registry;
using MMO.MasterServer.Utils;

namespace MMO.MasterServer.Handlers;

public sealed class LoginHandler
{
    private readonly GatewayClientConnectionHandler gateway;
    private readonly ClientRegistry clients;
    private readonly DataBase database;

    public LoginHandler(GatewayClientConnectionHandler gateway, ClientRegistry clients, DataBase database)
    {
        this.gateway = gateway;
        this.clients = clients;
        this.database = database;
    }

    public void Register() => gateway.PacketReceived += OnPacketReceivedAsync;

    private async Task OnPacketReceivedAsync(MasterClientConnection client, NetworkPacket packet)
    {
        if (!string.Equals(packet.Type, nameof(LoginRequestMessage), StringComparison.Ordinal)) return;

        LoginResultMessage result;
        try
        {
            LoginRequestMessage request = PacketSerializer.DeserializeMessage<LoginRequestMessage>(packet);
            result = Authenticate(client, request);
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"[Master/Login] Invalid login packet: {exception.Message}");
            result = new LoginResultMessage { Success = false, Error = "Invalid login request." };
        }

        NetworkPacket response = PacketSerializer.CreatePacket(result, packet.RequestId);
        await gateway.SendAsync(client, response).ConfigureAwait(false);
    }

    private LoginResultMessage Authenticate(MasterClientConnection client, LoginRequestMessage request)
    {
        if (client.AccountId is not null)
            return new LoginResultMessage { Success = false, Error = "Client is already authenticated." };

        DataBase.Account? account = database.ValidateCredentials(request.Username, request.Password);
        if (account is null)
        {
            Console.WriteLine($"[Master/Login] Login rejected for connection {client.GatewayConnectionId}.");
            return new LoginResultMessage { Success = false, Error = "Invalid username or password." };
        }

        if (!clients.TrySetAccount(client.GatewayConnectionId, account.AccountId))
            return new LoginResultMessage { Success = false, Error = "Account is already connected." };

        Console.WriteLine($"[Master/Login] Account '{account.Username}' authenticated on connection {client.GatewayConnectionId}.");
        return new LoginResultMessage { Success = true, AccountId = account.AccountId };
    }
}
