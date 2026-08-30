using Newtonsoft.Json;

namespace MMO.Unity.Core.Protocol
{
    public sealed class LoginResultMessage
    {
        [JsonProperty("success")] public bool Success { get; set; }
        [JsonProperty("accountId")] public long? AccountId { get; set; }
        [JsonProperty("error")] public string Error { get; set; }
    }
}
