using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MMO.Unity.Core.Networking
{
    public sealed class NetworkPacket
    {
        [JsonProperty("type")]
        public string Type { get; set; } = string.Empty;

        [JsonProperty("requestId")]
        public string RequestId { get; set; }

        [JsonProperty("data")]
        public JToken Data { get; set; }
    }
}
