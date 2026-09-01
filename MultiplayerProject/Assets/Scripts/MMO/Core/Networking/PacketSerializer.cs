using System;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MMO.Unity.Core.Networking
{
    public static class PacketSerializer
    {
        private static readonly JsonSerializer Serializer = JsonSerializer.CreateDefault();

        public static NetworkPacket CreatePacket<T>(T message, string requestId = null)
        {
            if (message == null) throw new ArgumentNullException(nameof(message));

            return new NetworkPacket
            {
                Type = typeof(T).Name,
                RequestId = requestId,
                Data = JToken.FromObject(message, Serializer)
            };
        }

        public static byte[] SerializePacket(NetworkPacket packet)
        {
            if (packet == null) throw new ArgumentNullException(nameof(packet));
            if (string.IsNullOrWhiteSpace(packet.Type)) throw new InvalidOperationException("Packet type cannot be empty.");
            return Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(packet, Formatting.None));
        }

        public static NetworkPacket Deserialize(byte[] payload)
        {
            NetworkPacket packet = JsonConvert.DeserializeObject<NetworkPacket>(Encoding.UTF8.GetString(payload));
            if (packet == null || string.IsNullOrWhiteSpace(packet.Type))
                throw new InvalidOperationException("Invalid network packet.");
            return packet;
        }

        public static T DeserializeMessage<T>(NetworkPacket packet)
        {
            if (packet == null || packet.Data == null) throw new InvalidOperationException("Packet data is missing.");
            return packet.Data.ToObject<T>(Serializer);
        }
    }
}
