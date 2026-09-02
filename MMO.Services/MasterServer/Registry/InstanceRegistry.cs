using MMO.Core.Enums;
using MMO.Core.Messages;

namespace MMO.MasterServer.Registry;

public sealed class InstanceRegistry
{
    private readonly object syncRoot = new();
    private readonly Dictionary<string, InstanceConnection> byInstanceId = new(StringComparer.OrdinalIgnoreCase);

    public bool TryRegister(int ownerConnectionId, InstanceRegisterMessage message, out InstanceConnection? instance)
    {
        instance = null;
        if (!IsValid(message)) return false;

        string instanceId = message.InstanceId.Trim();
        lock (syncRoot)
        {
            if (byInstanceId.TryGetValue(instanceId, out InstanceConnection? existing))
            {
                if (existing.OwnerConnectionId != ownerConnectionId || existing.InstanceType != message.InstanceType)
                    return false;

                existing.Host = message.Host.Trim();
                existing.Port = message.Port;
                existing.MaxPlayers = message.MaxPlayers;
                existing.State = message.State;
                existing.LastHeartbeat = DateTimeOffset.UtcNow;
                instance = existing;
                return true;
            }

            instance = new InstanceConnection
            {
                InstanceId = instanceId,
                InstanceType = message.InstanceType,
                Host = message.Host.Trim(),
                Port = message.Port,
                MaxPlayers = message.MaxPlayers,
                OwnerConnectionId = ownerConnectionId,
                State = message.State
            };
            byInstanceId[instanceId] = instance;
            return true;
        }
    }

    public bool UpdateHeartbeat(int ownerConnectionId, InstanceHeartbeatMessage message)
    {
        lock (syncRoot)
        {
            if (!byInstanceId.TryGetValue(message.InstanceId, out InstanceConnection? instance) ||
                instance.OwnerConnectionId != ownerConnectionId ||
                message.Players < 0 || message.Players > instance.MaxPlayers)
            {
                return false;
            }

            instance.Players = message.Players;
            instance.State = message.State;
            instance.LastHeartbeat = DateTimeOffset.UtcNow;
            return true;
        }
    }

    public bool Remove(int ownerConnectionId, string instanceId, out InstanceConnection? instance)
    {
        lock (syncRoot)
        {
            if (!byInstanceId.TryGetValue(instanceId, out instance) || instance.OwnerConnectionId != ownerConnectionId)
                return false;

            return byInstanceId.Remove(instance.InstanceId);
        }
    }

    public IReadOnlyCollection<InstanceConnection> RemoveByOwner(int ownerConnectionId)
    {
        lock (syncRoot)
        {
            InstanceConnection[] removed = [.. byInstanceId.Values.Where(x => x.OwnerConnectionId == ownerConnectionId)];
            foreach (InstanceConnection instance in removed)
                byInstanceId.Remove(instance.InstanceId);
            return removed;
        }
    }

    public InstanceConnection? GetByOwner(int ownerConnectionId)
    {
        lock (syncRoot)
            return byInstanceId.Values.FirstOrDefault(instance => instance.OwnerConnectionId == ownerConnectionId);
    }

    public InstanceConnection? GetAvailableWorld()
        => GetAvailable(InstanceType.World);

    public InstanceConnection? GetAvailable(InstanceType instanceType)
    {
        lock (syncRoot)
        {
            return byInstanceId.Values
                .Where(instance => instance.InstanceType == instanceType &&
                                   instance.State == InstanceState.Ready &&
                                   instance.Players < instance.MaxPlayers)
                .OrderBy(instance => instance.Players)
                .FirstOrDefault();
        }
    }

    public InstanceConnection? GetByInstanceId(string instanceId)
    {
        if (string.IsNullOrWhiteSpace(instanceId)) return null;
        lock (syncRoot)
            return byInstanceId.GetValueOrDefault(instanceId.Trim());
    }

    private static bool IsValid(InstanceRegisterMessage message) =>
        !string.IsNullOrWhiteSpace(message.InstanceId) &&
        !string.IsNullOrWhiteSpace(message.Host) &&
        message.Port is > 0 and <= ushort.MaxValue &&
        message.MaxPlayers > 0;
}
