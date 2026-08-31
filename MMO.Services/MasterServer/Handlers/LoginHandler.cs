using MMO.Core.Messages;
using MMO.Core.Networking;
using MMO.MasterServer.Data;
using MMO.MasterServer.Data.Entities;
using MMO.MasterServer.Registry;

namespace MMO.MasterServer.Handlers;

public sealed class LoginHandler
{
    private readonly GatewayClientConnectionHandler gateway;
    private readonly ClientRegistry clients;
    private readonly AccountRepository accounts;

    public LoginHandler(GatewayClientConnectionHandler gateway, ClientRegistry clients, AccountRepository accounts)
    {
        this.gateway = gateway;
        this.clients = clients;
        this.accounts = accounts;
    }

    public void Register() => gateway.PacketReceived += OnPacketReceivedAsync;

    private async Task OnPacketReceivedAsync(MasterClientConnection client, NetworkPacket packet)
    {
        if (!string.Equals(packet.Type, nameof(LoginRequestMessage), StringComparison.Ordinal)) return;

        LoginRequestMessage request;
        try
        {
            request = PacketSerializer.DeserializeMessage<LoginRequestMessage>(packet);
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"[Master/Login] Invalid login packet: {exception.Message}");
            await SendResultAsync(client, packet.RequestId, new LoginResultMessage
            {
                Success = false,
                Error = "Invalid login request."
            }).ConfigureAwait(false);
            return;
        }

        LoginResultMessage result;
        try
        {
            result = await AuthenticateAsync(client, request).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"[Master/Login] Authentication failed: {exception.Message}");
            result = new LoginResultMessage { Success = false, Error = "Login service unavailable." };
        }

        await SendResultAsync(client, packet.RequestId, result).ConfigureAwait(false);
    }

    private async Task<LoginResultMessage> AuthenticateAsync(MasterClientConnection client, LoginRequestMessage request)
    {
        if (client.AccountId is not null)
            return new LoginResultMessage { Success = false, Error = "Client is already authenticated." };

        Account? account = await accounts.ValidateCredentialsAsync(request.Username, request.Password).ConfigureAwait(false);
        if (account is null)
        {
            Console.WriteLine($"[Master/Login] Login rejected for connection {client.GatewayConnectionId}.");
            return new LoginResultMessage { Success = false, Error = "Invalid username or password." };
        }

        if (!clients.TrySetAccount(client.GatewayConnectionId, account.Id))
            return new LoginResultMessage { Success = false, Error = "Account is already connected." };

        Console.WriteLine($"[Master/Login] Account '{account.Username}' authenticated on connection {client.GatewayConnectionId}.");
        return new LoginResultMessage { Success = true, AccountId = account.Id };
    }

    private Task<bool> SendResultAsync(MasterClientConnection client, string? requestId, LoginResultMessage result)
    {
        NetworkPacket response = PacketSerializer.CreatePacket(result, requestId);
        return gateway.SendAsync(client, response);
    }
}
