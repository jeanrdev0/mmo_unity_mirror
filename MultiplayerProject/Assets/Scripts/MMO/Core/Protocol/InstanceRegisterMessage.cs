using Newtonsoft.Json;

namespace MMO.Unity.Core.Protocol
{
    public sealed class InstanceRegisterMessage
    {
        [JsonProperty("instanceId")] public string InstanceId { get; set; } = string.Empty;
        [JsonProperty("instanceType")] public InstanceType InstanceType { get; set; }
        [JsonProperty("host")] public string Host { get; set; } = string.Empty;
        [JsonProperty("port")] public int Port { get; set; }
        [JsonProperty("maxPlayers")] public int MaxPlayers { get; set; }
        [JsonProperty("state")] public InstanceState State { get; set; } = InstanceState.Starting;
    }
}
