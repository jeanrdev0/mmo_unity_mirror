using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace MMO.MasterServer.Registry;

public sealed class GameTicketRegistry
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);
    private readonly ConcurrentDictionary<string, GameTicket> tickets = new(StringComparer.Ordinal);

    public string Issue(int gatewayConnectionId, long accountId, long characterId, string characterName, string instanceId)
    {
        RemoveExpired();
        string value = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        tickets[value] = new GameTicket(
            gatewayConnectionId,
            accountId,
            characterId,
            characterName,
            instanceId,
            DateTimeOffset.UtcNow.Add(Lifetime));
        return value;
    }

    public bool TryConsume(string value, string instanceId, out GameTicket? ticket)
    {
        ticket = null;
        if (string.IsNullOrWhiteSpace(value) || !tickets.TryRemove(value, out GameTicket? candidate)) return false;
        if (candidate.ExpiresAt < DateTimeOffset.UtcNow ||
            !string.Equals(candidate.InstanceId, instanceId, StringComparison.OrdinalIgnoreCase)) return false;
        ticket = candidate;
        return true;
    }

    private void RemoveExpired()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        foreach ((string value, GameTicket ticket) in tickets)
            if (ticket.ExpiresAt < now) tickets.TryRemove(value, out _);
    }
}

public sealed record GameTicket(
    int GatewayConnectionId,
    long AccountId,
    long CharacterId,
    string CharacterName,
    string InstanceId,
    DateTimeOffset ExpiresAt);
