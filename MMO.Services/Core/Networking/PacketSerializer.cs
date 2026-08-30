using System.Text.Json;

namespace MMO.Core.Networking;

public static class PacketSerializer
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static NetworkPacket CreatePacket<T>(T message, string? requestId = null)
    {
        ArgumentNullException.ThrowIfNull(message);

        return new NetworkPacket
        {
            Type = typeof(T).Name,
            RequestId = requestId,
            Data = JsonSerializer.SerializeToElement(message, Options)
        };
    }

    public static byte[] Serialize<T>(T message, string? requestId = null) =>
        SerializePacket(CreatePacket(message, requestId));

    public static byte[] SerializePacket(NetworkPacket packet)
    {
        ArgumentNullException.ThrowIfNull(packet);

        if (string.IsNullOrWhiteSpace(packet.Type))
            throw new InvalidOperationException("Packet type cannot be empty.");

        return JsonSerializer.SerializeToUtf8Bytes(packet, Options);
    }

    public static NetworkPacket Deserialize(ReadOnlySpan<byte> data)
    {
        NetworkPacket packet = JsonSerializer.Deserialize<NetworkPacket>(data, Options)
            ?? throw new InvalidDataException("Packet payload is null.");

        if (string.IsNullOrWhiteSpace(packet.Type))
            throw new InvalidDataException("Packet type is missing.");

        return packet;
    }

    public static T DeserializeMessage<T>(NetworkPacket packet)
    {
        ArgumentNullException.ThrowIfNull(packet);

        return packet.Data.Deserialize<T>(Options)
            ?? throw new InvalidDataException($"Message '{packet.Type}' is invalid.");
    }
}
