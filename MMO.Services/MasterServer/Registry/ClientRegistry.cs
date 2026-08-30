namespace MMO.MasterServer.Registry;

public sealed class ClientRegistry
{
    private readonly object syncRoot = new();
    private readonly Dictionary<int, MasterClientConnection> byGatewayConnection = [];
    private readonly Dictionary<long, MasterClientConnection> byAccount = [];
    private readonly Dictionary<long, MasterClientConnection> byCharacter = [];

    public bool TryAdd(int gatewayConnectionId)
    {
        if (gatewayConnectionId <= 0) return false;
        lock (syncRoot)
            return byGatewayConnection.TryAdd(gatewayConnectionId, new MasterClientConnection
            {
                GatewayConnectionId = gatewayConnectionId
            });
    }

    public MasterClientConnection? Remove(int gatewayConnectionId)
    {
        lock (syncRoot)
        {
            if (!byGatewayConnection.Remove(gatewayConnectionId, out MasterClientConnection? client)) return null;
            if (client.AccountId is long accountId) byAccount.Remove(accountId);
            if (client.CharacterId is long characterId) byCharacter.Remove(characterId);
            return client;
        }
    }

    public void Synchronize(IEnumerable<int> connectionIds)
    {
        HashSet<int> current = [.. connectionIds.Where(id => id > 0)];
        lock (syncRoot)
        {
            foreach (int connectionId in current)
            {
                byGatewayConnection.TryAdd(connectionId, new MasterClientConnection
                {
                    GatewayConnectionId = connectionId
                });
            }

            foreach (int staleId in byGatewayConnection.Keys.Where(id => !current.Contains(id)).ToArray())
                RemoveUnderLock(staleId);
        }
    }

    public void Clear()
    {
        lock (syncRoot)
        {
            byGatewayConnection.Clear();
            byAccount.Clear();
            byCharacter.Clear();
        }
    }

    public MasterClientConnection? GetByGatewayConnection(int connectionId)
    {
        lock (syncRoot) return byGatewayConnection.GetValueOrDefault(connectionId);
    }

    public MasterClientConnection? GetByAccount(long accountId)
    {
        lock (syncRoot) return byAccount.GetValueOrDefault(accountId);
    }

    public MasterClientConnection? GetByCharacter(long characterId)
    {
        lock (syncRoot) return byCharacter.GetValueOrDefault(characterId);
    }

    public bool TrySetAccount(int connectionId, long accountId)
    {
        if (accountId <= 0) return false;
        lock (syncRoot)
        {
            if (!byGatewayConnection.TryGetValue(connectionId, out MasterClientConnection? client)) return false;
            if (byAccount.TryGetValue(accountId, out MasterClientConnection? existing) && existing != client) return false;
            if (client.AccountId is long previous) byAccount.Remove(previous);
            client.AccountId = accountId;
            byAccount[accountId] = client;
            return true;
        }
    }

    public bool TrySetCharacter(int connectionId, long characterId)
    {
        if (characterId <= 0) return false;
        lock (syncRoot)
        {
            if (!byGatewayConnection.TryGetValue(connectionId, out MasterClientConnection? client) || client.AccountId is null)
                return false;
            if (byCharacter.TryGetValue(characterId, out MasterClientConnection? existing) && existing != client) return false;
            if (client.CharacterId is long previous) byCharacter.Remove(previous);
            client.CharacterId = characterId;
            client.CurrentInstanceId = null;
            byCharacter[characterId] = client;
            return true;
        }
    }

    public bool TrySetCurrentInstance(int connectionId, string? instanceId)
    {
        lock (syncRoot)
        {
            if (!byGatewayConnection.TryGetValue(connectionId, out MasterClientConnection? client) || client.CharacterId is null)
                return false;
            client.CurrentInstanceId = string.IsNullOrWhiteSpace(instanceId) ? null : instanceId.Trim();
            return true;
        }
    }

    private void RemoveUnderLock(int gatewayConnectionId)
    {
        if (!byGatewayConnection.Remove(gatewayConnectionId, out MasterClientConnection? client)) return;
        if (client.AccountId is long accountId) byAccount.Remove(accountId);
        if (client.CharacterId is long characterId) byCharacter.Remove(characterId);
    }
}
