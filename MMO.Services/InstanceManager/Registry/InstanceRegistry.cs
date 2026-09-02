using MMO.Core.Enums;
using MMO.Core.Messages;

namespace MMO.InstanceManager.Registry;

public sealed class InstanceRegistry
{
    private readonly object syncRoot = new();
    private readonly Dictionary<int, ManagedInstance> byConnection = [];
    private readonly Dictionary<string, ManagedInstance> byInstanceId = new(StringComparer.OrdinalIgnoreCase);

    public bool TryRegister(int connectionId, InstanceRegisterMessage message, out ManagedInstance? instance)
    {
        instance = null;
        if (message.InstanceType == InstanceType.World || !IsValid(message)) return false;

        string instanceId = message.InstanceId.Trim();
        lock (syncRoot)
        {
            if (byInstanceId.ContainsKey(instanceId) || byConnection.ContainsKey(connectionId)) return false;

            instance = new ManagedInstance
            {
                ConnectionId = connectionId,
                InstanceId = instanceId,
                InstanceType = message.InstanceType,
                Host = message.Host.Trim(),
                Port = message.Port,
                MaxPlayers = message.MaxPlayers,
                State = message.State
            };
            byConnection[connectionId] = instance;
            byInstanceId[instanceId] = instance;
            return true;
        }
    }

    public bool UpdateHeartbeat(int connectionId, InstanceHeartbeatMessage message)
    {
        lock (syncRoot)
        {
            if (!byConnection.TryGetValue(connectionId, out ManagedInstance? instance) ||
                !string.Equals(instance.InstanceId, message.InstanceId, StringComparison.OrdinalIgnoreCase) ||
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

    public ManagedInstance? RemoveByConnection(int connectionId)
    {
        lock (syncRoot)
        {
            if (!byConnection.Remove(connectionId, out ManagedInstance? instance)) return null;
            byInstanceId.Remove(instance.InstanceId);
            return instance;
        }
    }

    public ManagedInstance? RemoveByInstanceId(string instanceId)
    {
        lock (syncRoot)
        {
            if (!byInstanceId.Remove(instanceId, out ManagedInstance? instance)) return null;
            byConnection.Remove(instance.ConnectionId);
            return instance;
        }
    }

    public IReadOnlyCollection<ManagedInstance> GetAll()
    {
        lock (syncRoot)
            return [.. byInstanceId.Values];
    }

    public ManagedInstance? GetByInstanceId(string instanceId)
    {
        if (string.IsNullOrWhiteSpace(instanceId)) return null;
        lock (syncRoot)
            return byInstanceId.GetValueOrDefault(instanceId.Trim());
    }

    public ManagedInstance? GetAvailable(InstanceType instanceType)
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

    private static bool IsValid(InstanceRegisterMessage message) =>
        !string.IsNullOrWhiteSpace(message.InstanceId) &&
        !string.IsNullOrWhiteSpace(message.Host) &&
        message.Port is > 0 and <= ushort.MaxValue &&
        message.MaxPlayers > 0;
}
