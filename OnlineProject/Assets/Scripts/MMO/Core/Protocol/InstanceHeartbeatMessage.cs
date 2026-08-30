using Newtonsoft.Json;

namespace MMO.Unity.Core.Protocol
{
    public sealed class InstanceHeartbeatMessage
    {
        [JsonProperty("instanceId")] public string InstanceId { get; set; } = string.Empty;
        [JsonProperty("players")] public int Players { get; set; }
        [JsonProperty("state")] public InstanceState State { get; set; }
    }
}
