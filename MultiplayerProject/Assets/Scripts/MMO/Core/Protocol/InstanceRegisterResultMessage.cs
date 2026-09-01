using Newtonsoft.Json;

namespace MMO.Unity.Core.Protocol
{
    public sealed class InstanceRegisterResultMessage
    {
        [JsonProperty("instanceId")] public string InstanceId { get; set; } = string.Empty;
        [JsonProperty("success")] public bool Success { get; set; }
        [JsonProperty("error")] public string Error { get; set; }
    }
}
